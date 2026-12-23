using PantryCooks.BuildingBlocks.Kitchen;

namespace PantryCooks.Household.Domain.Managers.ShoppingLists;

/// <summary>
/// How a list reads (SL-02, RP.5.3, PC-421): the same ingredient from several recipes as one thing to buy, its amounts
/// added up across units. Worked out on every read from the lines as they were added, and stored nowhere, so taking a
/// recipe's lines off later needs nothing undone and no amount is ever overwritten.
/// </summary>
/// <remarks>
/// <code>
/// An item    every line naming one Catalog ingredient, under its name; any other line is an item of its own
/// An entry   what is ticked: lines of one item, all ticked or all not, that can be added up
///   volume   tsp tbsp fl-oz cup pint quart gallon ml l, with each other, US and metric alike
///   weight   oz lb g kg, with each other
///   count    a plain count, with another counting in the same word: 4 eggs and 2 eggs, 2 cloves and 3 cloves
///   alone    anything else: no amount, an amount in its words, a container of a size, an amount too large to add
/// A total    added exactly, a family at a time, then said in the system of the earliest line that has one (a spoon
///            belongs to neither), and rounded once by the kitchen table, "about" when it moved more than 10%
/// </code>
/// Volume never meets weight here: that needs a density, which a list does not have. An entry of one line says its amount
/// exactly as the recipe page did, and every entry lists each line's own amount beside the total, so nothing a recipe
/// said is lost to the rounding.
/// </remarks>
internal static class ShoppingListMerge
{
    /// <summary>Spoons are in both systems (RP.2.2), so a line in them does not choose the system a total is said in.</summary>
    private static readonly HashSet<string> Spoons = new(StringComparer.Ordinal) { "tsp", "tbsp" };

    /// <summary>
    /// The list's items, in the order their first line was added. <paramref name="names"/> is what each of the
    /// household's people is called here, which a line says it was added by (PC-410, RP.5.7); pass none where the read
    /// is only counting.
    /// </summary>
    public static IReadOnlyList<ShoppingListItemServiceModel> Items(
        IReadOnlyList<ShoppingListLine> lines, IReadOnlyDictionary<Guid, string>? names = null)
    {
        ArgumentNullException.ThrowIfNull(lines);

        return [.. lines
            .OrderBy(line => line.AddedAt).ThenBy(line => line.Id)
            .GroupBy(line => line.IngredientKey is { } key ? "i:" + key : "l:" + line.Id.ToString("N"))
            .Select(group => Item(group.Key, [.. group], names))];
    }

    /// <summary>What this household calls whoever added the line, or null: never an account id.</summary>
    internal static string? AddedBy(ShoppingListLine line, IReadOnlyDictionary<Guid, string>? names) =>
        line.AddedByAccountId is { } account && names is not null && names.TryGetValue(account, out var name) ? name : null;

    private static ShoppingListItemServiceModel Item(
        string key, IReadOnlyList<ShoppingListLine> lines, IReadOnlyDictionary<Guid, string>? names)
    {
        var entries = lines
            .GroupBy(line => (Checked: line.CheckedAt is not null, Kind: KindOf(line)))
            .SelectMany(group => Entries(key, group.Key.Kind, group.Key.Checked, [.. group], names))
            .OrderBy(entry => entry.First)
            .Select(entry => entry.Model)
            .ToList();

        return new ShoppingListItemServiceModel(key, NameOf(lines), entries);
    }

    /// <summary>An ingredient's name as Recipes gave it; a line without one is named by its own words.</summary>
    private static string NameOf(IReadOnlyList<ShoppingListLine> lines) =>
        lines.Select(line => line.IngredientName).FirstOrDefault(name => !string.IsNullOrWhiteSpace(name))
        ?? lines.FirstOrDefault(line => line.Amount is not null)?.Label
        ?? lines[0].Label;

    /// <summary>What a line can be added up with: <c>volume</c>, <c>weight</c>, <c>count:word</c>, or alone.</summary>
    private static string KindOf(ShoppingListLine line)
    {
        if (line.Amount is null || line.IngredientKey is null || Low(line) is null)
        {
            return Alone(line);
        }

        if (KitchenUnits.TryGet(line.Unit, out var family, out _))
        {
            return KitchenUnits.IsVolume(family) ? "volume" : "weight";
        }

        return line.PlainCount ? "count:" + (line.CountWord ?? string.Empty).ToLowerInvariant() : Alone(line);
    }

    private static string Alone(ShoppingListLine line) => "alone:" + line.Id.ToString("N");

    private static IEnumerable<(DateTimeOffset First, ShoppingListEntryServiceModel Model)> Entries(
        string itemKey, string kind, bool isChecked, IReadOnlyList<ShoppingListLine> lines, IReadOnlyDictionary<Guid, string>? names)
    {
        var key = $"{itemKey}/{(kind.StartsWith("alone:", StringComparison.Ordinal) ? kind[6..] : kind)}/{(isChecked ? "ticked" : "to-buy")}";

        if (lines.Count > 1 && Total(kind, lines) is { } total)
        {
            yield return (lines[0].AddedAt, new ShoppingListEntryServiceModel(
                key, null, total.Amount, total.About, isChecked, Sources(lines, names)));
            yield break;
        }

        // One line, or lines that cannot be added up exactly: each says its own amount, as it was added.
        foreach (var line in lines)
        {
            var own = lines.Count == 1 ? key : $"{key}/{line.Id:N}";
            yield return (line.AddedAt, new ShoppingListEntryServiceModel(
                own,
                OwnWords(line),
                line.Amount,
                About: false,
                isChecked,
                Sources([line], names)));
        }
    }

    /// <summary>
    /// The words an entry under an ingredient says for itself: a recipe line whose amount is in its words, or what a cook
    /// typed and matched (RP.5.6) — "whole milk" under Milk. Words that are only the ingredient's name say nothing more.
    /// </summary>
    private static string? OwnWords(ShoppingListLine line) =>
        line.Amount is null && line.IngredientKey is not null
            && !string.Equals(line.Label, line.IngredientName, StringComparison.OrdinalIgnoreCase)
            ? line.Label
            : null;

    private static IReadOnlyList<ShoppingListEntrySourceServiceModel> Sources(
        IReadOnlyList<ShoppingListLine> lines, IReadOnlyDictionary<Guid, string>? names) =>
        [.. lines.Select(line => new ShoppingListEntrySourceServiceModel(
            line.Id,
            line.Amount,
            line.RecipeId is { } recipeId
                ? new ShoppingLineRecipeServiceModel(recipeId, line.RecipeTitle ?? string.Empty, line.RecipeSlug ?? string.Empty)
                : null,
            AddedBy(line, names)))];

    /// <summary>The lines' total in words, or null when it cannot be worked out exactly — then each line stands alone.</summary>
    private static (string Amount, bool About)? Total(string kind, IReadOnlyList<ShoppingListLine> lines)
    {
        try
        {
            return kind switch
            {
                "volume" or "weight" => Measured(lines),
                _ when kind.StartsWith("count:", StringComparison.Ordinal) => Counted(lines, lines[0].CountWord),
                _ => null,
            };
        }
        catch (OverflowException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            // A total past what an amount may hold (Exact.ToRational): said line by line instead.
            return null;
        }
    }

    private static (string Amount, bool About) Measured(IReadOnlyList<ShoppingListLine> lines)
    {
        // Each family is added up in its own base unit first, so the one conversion between systems happens once.
        var totals = new Dictionary<MeasureFamily, (Exact Low, Exact High)>();
        var anyRange = false;
        MeasureFamily? chosen = null;
        MeasureFamily? spoons = null;

        foreach (var line in lines)
        {
            KitchenUnits.TryGet(line.Unit, out var family, out var size);
            var low = Low(line)!.Value * size;
            var high = (High(line) ?? Low(line)!.Value) * size;
            anyRange |= High(line) is not null;

            totals[family] = totals.TryGetValue(family, out var sum) ? (sum.Low + low, sum.High + high) : (low, high);
            if (Spoons.Contains(line.Unit!))
            {
                spoons ??= family;
            }
            else
            {
                chosen ??= family;
            }
        }

        var target = chosen ?? spoons!.Value;
        var (totalLow, totalHigh) = totals.TryGetValue(target, out var own) ? own : (Exact.Zero, Exact.Zero);
        if (totals.TryGetValue(KitchenUnits.Opposite(target), out var other))
        {
            var opposite = KitchenUnits.Opposite(target);
            totalLow += KitchenUnits.Across(opposite, other.Low);
            totalHigh += KitchenUnits.Across(opposite, other.High);
        }

        var rounded = KitchenRounding.Round(KitchenUnits.BaseOf(target), totalLow, anyRange ? totalHigh : null);
        var plural = EnglishCount.IsPlural(rounded.High ?? rounded.Low);
        return (Say(rounded, rounded.UnitKey is { } unit ? KitchenWords.UnitWord(unit, plural) : null), rounded.About || rounded.Smallest);
    }

    private static (string Amount, bool About) Counted(IReadOnlyList<ShoppingListLine> lines, string? word)
    {
        var low = Exact.Zero;
        var high = Exact.Zero;
        var anyRange = false;

        foreach (var line in lines)
        {
            low += Low(line)!.Value;
            high += High(line) ?? Low(line)!.Value;
            anyRange |= High(line) is not null;
        }

        var rounded = KitchenRounding.Round(null, low, anyRange ? high : null);
        var plural = EnglishCount.IsPlural(rounded.High ?? rounded.Low);
        return (Say(rounded, string.IsNullOrEmpty(word) ? null : EnglishCount.Inflect(word, plural)), rounded.About || rounded.Smallest);
    }

    /// <summary>"3 cups", "720 ml", "5 cloves", "6": the figure, and the word when there is one.</summary>
    private static string Say(RoundedAmount rounded, string? word)
    {
        // Held to what a stored amount may be, as a recipe's scaled amount is: a total no recipe could hold is not said.
        _ = rounded.Low.ToRational();
        _ = rounded.High?.ToRational();

        var figure = KitchenWords.Figure(rounded);
        return word is null ? figure : $"{figure} {word}";
    }

    private static Exact? Low(ShoppingListLine line) =>
        line.Numerator is { } numerator && line.Denominator is { } denominator && numerator > 0 && denominator > 0
            ? Exact.Of(numerator, denominator)
            : null;

    private static Exact? High(ShoppingListLine line) =>
        line.QuantityKind == "range" && line.HighNumerator is { } numerator && line.HighDenominator is { } denominator
        && numerator > 0 && denominator > 0
            ? Exact.Of(numerator, denominator)
            : null;
}

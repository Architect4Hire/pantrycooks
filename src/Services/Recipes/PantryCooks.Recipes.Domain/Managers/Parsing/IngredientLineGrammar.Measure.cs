namespace PantryCooks.Recipes.Domain.Managers.Parsing;

/// <summary>
/// The measure an ingredient line begins with, as its author typed it (RP.2.1, PC-229): the amount, any aside before
/// the unit, a size, the unit word and any aside after it — "2 cans (15 oz each)" — and the words that follow.
/// </summary>
/// <param name="Quantity">The amount the line begins with.</param>
/// <param name="UnitKey">Catalog's unit key, or null.</param>
/// <param name="UnitText">The author's unit, size included ("medium stalks"), as the parse stores it; or null.</param>
/// <param name="Size">A size before the unit — "medium" — or null.</param>
/// <param name="UnitWord">The author's unit word alone — "stalks", "Tbsp" — or null when the line counts the item itself.</param>
/// <param name="AsidesBefore">Bracketed asides and sizes between the amount and the unit: "1 (15 oz) can".</param>
/// <param name="AsidesAfter">Bracketed asides straight after the unit: "2 cans (15 oz each)".</param>
/// <param name="Rest">Everything after the measure, as the author wrote it (spacing tidied): "chickpeas, drained".</param>
/// <param name="SecondMeasure">
/// An aside holds an amount of its own that is not a container's size — "2 tbsp (30 ml)", "1 cup (about 240 ml)" — which
/// a scaled amount would leave beside it wrong, so such a line is not scaled (PC-229).
/// </param>
public sealed record LeadingMeasure(
    LineQuantity Quantity,
    string? UnitKey,
    string? UnitText,
    string? Size,
    string? UnitWord,
    IReadOnlyList<string> AsidesBefore,
    IReadOnlyList<string> AsidesAfter,
    string Rest,
    bool SecondMeasure = false);

public static partial class IngredientLineGrammar
{
    /// <summary>
    /// The measure <paramref name="text"/> begins with, read by the same rules <see cref="Read(string)"/> reads it
    /// by, or null when the line does not begin with one — a label, "Optional:", "Juice of 1 lemon", "a few sprigs" —
    /// or holds two ("1 cup plus 2 tablespoons"). Scaling rewrites only this part of the author's line and keeps the
    /// rest of it word for word, so a line whose amount is anywhere else is shown as written instead (PC-229).
    /// </summary>
    public static LeadingMeasure? ReadMeasure(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var work = Clean(text);
        var position = 0;

        if (ReadQuantity(work, ref position, []) is not { Quantity: { } quantity } read)
        {
            return null;
        }

        var before = new List<string>();
        var reasons = new List<string>();
        var rest = ReadAside(work[position..].TrimStart(), before, reasons, precedingUnit: null);
        var words = rest.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);

        string? size = null;
        if (words.Length >= 2 && SizeWords.Contains(words[0]) && IngredientUnits.IsUnitWord(words[1]))
        {
            size = words[0];
            words = rest[words[0].Length..].TrimStart().Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        }

        string? unitKey = null;
        string? unitText = null;
        string? unitWord = null;
        var after = new List<string>();

        if (IngredientUnits.Read(words, amountGiven: true) is { } unit)
        {
            unitKey = unit.Key;
            unitWord = unit.Text;
            unitText = size is null ? unit.Text : $"{size} {unit.Text}";
            rest = ReadAside(string.Join(' ', words.Skip(unit.Taken)).TrimStart(), after, reasons, unit.Text);
        }
        else
        {
            size = null;
            if (read.Article && words.Length > 0 && VagueWords.Contains(words[0]))
            {
                return null;
            }
        }

        if (CompoundPattern().IsMatch(rest))
        {
            return null;
        }

        // The grammar's own reading of each aside: a container's size is the package's and stays as written; any other
        // amount in brackets is a second measure of the same ingredient.
        return new LeadingMeasure(
            quantity, unitKey, unitText, size, unitWord, before, after, rest.Trim(), reasons.Contains(ParseReasons.AsideAmount));
    }

    /// <summary>Whether the author's unit word is a container — a can, a jar, a package — whose size is not the cook's to change.</summary>
    internal static bool IsContainer(string? unitWord) =>
        unitWord is not null && Containers.Contains(unitWord.TrimEnd('.'));
}

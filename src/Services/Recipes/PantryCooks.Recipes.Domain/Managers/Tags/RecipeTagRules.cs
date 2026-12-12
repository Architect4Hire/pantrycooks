using System.Security.Cryptography;
using System.Text;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Domain.Managers.Tags;

/// <summary>Whether a tag is about an allergen or a diet.</summary>
public static class RecipeTagKinds
{
    public const string Allergen = "allergen";

    public const string Diet = "diet";
}

/// <summary>The states a tag may be in (RP.1.9). Each kind has three; one of them is always "not confirmed".</summary>
public static class RecipeTagStates
{
    /// <summary>An ingredient the recipe uses is, or is made from, the allergen.</summary>
    public const string Contains = "contains";

    /// <summary>Every ingredient is known not to be made from the allergen. Cross-contact is not assessed.</summary>
    public const string DoesNotContain = "does-not-contain";

    /// <summary>Every ingredient is known to suit the diet.</summary>
    public const string Suitable = "suitable";

    /// <summary>An ingredient the recipe uses is known not to suit the diet.</summary>
    public const string NotSuitable = "not-suitable";

    /// <summary>Not every ingredient is known: never read as "free of" or "suitable".</summary>
    public const string NotConfirmed = "not-confirmed";

    /// <summary>The states a tag of <paramref name="kind"/> may be set to.</summary>
    public static IReadOnlyList<string> For(string kind) => kind == RecipeTagKinds.Allergen
        ? [Contains, DoesNotContain, NotConfirmed]
        : [Suitable, NotSuitable, NotConfirmed];

    /// <summary>
    /// Whether <paramref name="state"/> tells a cook they may go ahead — free of an allergen, suited to a diet. A
    /// moderator's override to one of these holds only for the lines it was made against (PC-151).
    /// </summary>
    public static bool IsPermissive(string state) => state is DoesNotContain or Suitable;

    /// <summary>
    /// Whether <paramref name="state"/> is the ingredients showing the tag against the cook — an ingredient known to
    /// contain the allergen or not to suit the diet. No override says otherwise: the fact is corrected in Catalog or on
    /// the line (PC-151).
    /// </summary>
    public static bool IsKnownAgainst(string state) => state is Contains or NotSuitable;
}

/// <summary>Where a tag's state came from.</summary>
public static class RecipeTagBases
{
    /// <summary>Worked out from the recipe's ingredients on this read.</summary>
    public const string Computed = "computed";

    /// <summary>A moderator's override, with its reason.</summary>
    public const string Override = "override";
}

/// <summary>One tag a recipe has: its key, its kind and its words.</summary>
/// <param name="Key">The tag's key — Catalog's allergen and diet keys, and <c>high-protein</c>.</param>
/// <param name="Kind">One of <see cref="RecipeTagKinds"/>.</param>
/// <param name="Name">The words a page shows: the catalogue's own name for it.</param>
/// <param name="NeedsNutrition">
/// True for a tag that depends on amounts per serving — low-carb, high-protein — which RC-08's nutrition (RP.10.11)
/// will compute; until then only a moderator sets it (PC-150).
/// </param>
public sealed record RecipeTag(string Key, string Kind, string Name, bool NeedsNutrition = false);

/// <summary>What the rules make of one tag on one read: its state and the lines that made it so.</summary>
/// <param name="Tag">The tag.</param>
/// <param name="State">One of <see cref="RecipeTagStates"/>.</param>
/// <param name="LineIds">
/// For <c>contains</c> and <c>not-suitable</c>, the lines whose ingredient makes it so; for <c>not-confirmed</c>, the
/// lines nothing is known about; empty otherwise.
/// </param>
internal sealed record ComputedTag(RecipeTag Tag, string State, IReadOnlyList<Guid> LineIds);

/// <summary>What the projection knows about one ingredient a line names (RP.1.9).</summary>
/// <param name="HasFacts">Whether Catalog's answers have reached the projection at all.</param>
/// <param name="Allergens">Each answered allergen's status.</param>
/// <param name="Diets">Each answered diet's status.</param>
internal sealed record IngredientFactsRecord(
    bool HasFacts,
    IReadOnlyDictionary<string, string> Allergens,
    IReadOnlyDictionary<string, string> Diets,
    IngredientMeasureFacts? Measures = null);

/// <summary>
/// What converting an amount of the ingredient needs (RP.2.2): its density as Catalog's editor entered it, or null,
/// and how a recipe measures it — one of <c>IngredientMeasures</c>, or null for no answer. Not part of a tag's
/// fingerprint: a density says nothing about allergens.
/// </summary>
internal sealed record IngredientMeasureFacts(DensityFact? Density, string? Measure);

/// <summary>So many grams for an amount of a volume unit: "125 g per 1 cup".</summary>
internal sealed record DensityFact(decimal Grams, decimal Amount, string Unit);

/// <summary>
/// A recipe's diet tags and allergen flags (RP.1.9, RC-07), worked out from its ingredients on every read and stored
/// nowhere — deterministic code, never a model (<c>.claude/rules/ai.md</c>). The rule, per tag (PC-149):
/// </summary>
/// <remarks>
/// <para>
/// A line is <b>known</b> for a tag only when its parse is trusted (parsed or confirmed), it names a canonical
/// ingredient, the projection holds Catalog's answers for that ingredient, and one of them is about the tag. Everything
/// else — a line not yet parsed, one waiting for a person, one that names no ingredient (even confirmed so), one whose
/// ingredient has no answer — is unknown, and an unknown line makes the tag <b>not confirmed</b>, never "free of".
/// </para>
/// <list type="bullet">
/// <item>An allergen is <c>contains</c> when any known line's ingredient contains it — an optional line too;
/// <c>does-not-contain</c> only when there is at least one line and every line is known not to contain it.</item>
/// <item>Vegetarian, vegan and gluten-free are <c>not-suitable</c> when any known line's ingredient is not suitable;
/// <c>suitable</c> only when there is at least one line and every one is known to suit it.</item>
/// <item>Dairy-free is the milk allergen's answer: contains is not suitable, does not contain is suitable.</item>
/// <item>Low-carb and high-protein are always not confirmed until nutrition per serving exists (PC-150).</item>
/// </list>
/// </remarks>
internal static class RecipeTagRules
{
    /// <summary>The diet tags, in the order a page shows them, with the catalogue's names.</summary>
    public static IReadOnlyList<RecipeTag> Diets { get; } =
    [
        new("vegetarian", RecipeTagKinds.Diet, "Vegetarian"),
        new("vegan", RecipeTagKinds.Diet, "Vegan"),
        new("gluten-free", RecipeTagKinds.Diet, "Gluten-free"),
        new("dairy-free", RecipeTagKinds.Diet, "Dairy-free"),
        new("low-carb", RecipeTagKinds.Diet, "Low-carb", NeedsNutrition: true),
        new("high-protein", RecipeTagKinds.Diet, "High-protein", NeedsNutrition: true),
    ];

    /// <summary>The nine major food allergens, in the catalogue's order and words.</summary>
    public static IReadOnlyList<RecipeTag> Allergens { get; } =
    [
        new("milk", RecipeTagKinds.Allergen, "Milk"),
        new("eggs", RecipeTagKinds.Allergen, "Eggs"),
        new("fish", RecipeTagKinds.Allergen, "Fish"),
        new("crustacean-shellfish", RecipeTagKinds.Allergen, "Crustacean shellfish"),
        new("tree-nuts", RecipeTagKinds.Allergen, "Tree nuts"),
        new("peanuts", RecipeTagKinds.Allergen, "Peanuts"),
        new("wheat", RecipeTagKinds.Allergen, "Wheat"),
        new("soybeans", RecipeTagKinds.Allergen, "Soybeans"),
        new("sesame", RecipeTagKinds.Allergen, "Sesame"),
    ];

    /// <summary>Every tag, diets first.</summary>
    public static IReadOnlyList<RecipeTag> All { get; } = [.. Diets, .. Allergens];

    public static RecipeTag? Find(string key) => All.FirstOrDefault(tag => tag.Key == key);

    /// <summary>The diet that is the milk allergen's answer and is never overridden on its own (PC-153).</summary>
    public const string DairyFree = "dairy-free";

    /// <summary>Dairy-free for a milk state: contains is not suitable, does not contain is suitable, else not confirmed.</summary>
    public static string DairyFreeFor(string milk) => milk switch
    {
        RecipeTagStates.Contains => RecipeTagStates.NotSuitable,
        RecipeTagStates.DoesNotContain => RecipeTagStates.Suitable,
        _ => RecipeTagStates.NotConfirmed,
    };

    /// <summary>
    /// The allergens that, contained, mean a diet is not suitable — Catalog's own contradictions (PC-153): vegan and
    /// milk, eggs, fish or shellfish; vegetarian and fish or shellfish; gluten-free and wheat.
    /// </summary>
    public static IReadOnlyList<string> AllergensAgainst(string diet) => diet switch
    {
        "vegan" => ["milk", "eggs", "fish", "crustacean-shellfish"],
        "vegetarian" => ["fish", "crustacean-shellfish"],
        "gluten-free" => ["wheat"],
        _ => [],
    };

    /// <summary>Whether saying <paramref name="state"/> for <paramref name="diet"/> contradicts the allergens in effect.</summary>
    public static bool Contradicts(string diet, string state, IReadOnlyDictionary<string, string> allergens) =>
        state == RecipeTagStates.Suitable
        && AllergensAgainst(diet).Any(allergen => allergens.TryGetValue(allergen, out var held) && held == RecipeTagStates.Contains);

    /// <summary>Every tag's state for <paramref name="lines"/>, the recipe's lines in order.</summary>
    public static IReadOnlyList<ComputedTag> Compute(
        IReadOnlyList<RecipeIngredientLineRecord> lines, IReadOnlyDictionary<Guid, IngredientFactsRecord> facts)
    {
        string? Answer(RecipeIngredientLineRecord line, Func<IngredientFactsRecord, IReadOnlyDictionary<string, string>> of, string key) =>
            line.Parse is { } parse
            && ParseStatuses.IsTrusted(parse.Parse.Status)
            && parse.Parse.IngredientId is { } ingredient
            && facts.TryGetValue(ingredient, out var known)
            && known.HasFacts
            && of(known).TryGetValue(key, out var status)
                ? status
                : null;

        ComputedTag Judge(RecipeTag tag, Func<RecipeIngredientLineRecord, string?> answerOf, string bad, string good, string badState, string goodState)
        {
            var answers = lines.Select(line => (line.Id, Answer: answerOf(line))).ToList();
            var against = answers.Where(each => each.Answer == bad).Select(each => each.Id).ToList();
            if (against.Count > 0)
            {
                return new ComputedTag(tag, badState, against);
            }

            var unknown = answers.Where(each => each.Answer != good).Select(each => each.Id).ToList();
            return lines.Count > 0 && unknown.Count == 0
                ? new ComputedTag(tag, goodState, [])
                : new ComputedTag(tag, RecipeTagStates.NotConfirmed, unknown);
        }

        ComputedTag Allergen(RecipeTag tag) => Judge(
            tag,
            line => Answer(line, known => known.Allergens, tag.Key),
            IngredientFacts.Contains,
            IngredientFacts.DoesNotContain,
            RecipeTagStates.Contains,
            RecipeTagStates.DoesNotContain);

        var computed = new List<ComputedTag>();

        foreach (var tag in Diets)
        {
            if (tag.NeedsNutrition)
            {
                computed.Add(new ComputedTag(tag, RecipeTagStates.NotConfirmed, []));
                continue;
            }

            computed.Add(tag.Key == "dairy-free"

                // Dairy-free is the milk allergen's answer, so the two can never disagree.
                ? Judge(
                    tag,
                    line => Answer(line, known => known.Allergens, "milk"),
                    IngredientFacts.Contains,
                    IngredientFacts.DoesNotContain,
                    RecipeTagStates.NotSuitable,
                    RecipeTagStates.Suitable)
                : Judge(
                    tag,
                    line => Answer(line, known => known.Diets, tag.Key),
                    IngredientFacts.NotSuitable,
                    IngredientFacts.Suitable,
                    RecipeTagStates.NotSuitable,
                    RecipeTagStates.Suitable));
        }

        computed.AddRange(Allergens.Select(Allergen));
        return computed;
    }

    /// <summary>
    /// What a recipe's lines say, as one value: each line's id, text, parse status and ingredient, and what Catalog says
    /// about that ingredient's allergens and diets, in order. A moderator's permissive override is made against it and
    /// holds only while it is unchanged (PC-151): a line added, removed, re-worded or re-parsed changes it, and so does
    /// Catalog correcting an ingredient's answer.
    /// </summary>
    public static string Fingerprint(
        IReadOnlyList<RecipeIngredientLineRecord> lines, IReadOnlyDictionary<Guid, IngredientFactsRecord> facts)
    {
        var text = new StringBuilder();
        foreach (var line in lines)
        {
            text.Append(line.Id.ToString("N"))
                .Append('\u001f').Append(line.Text)
                .Append('\u001f').Append(line.Parse?.Parse.Status)
                .Append('\u001f').Append(line.Parse?.Parse.IngredientId?.ToString("N"));

            if (line.Parse?.Parse.IngredientId is { } ingredient && facts.TryGetValue(ingredient, out var known))
            {
                text.Append('\u001f').Append(known.HasFacts);
                foreach (var (key, status) in known.Allergens.Concat(known.Diets).OrderBy(pair => pair.Key, StringComparer.Ordinal))
                {
                    text.Append('\u001f').Append(key).Append('=').Append(status);
                }
            }

            text.Append('\u001e');
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }
}

using PantryCooks.BuildingBlocks.Text;
namespace PantryCooks.Catalog.Domain.Managers.Ingredients;

// EF entities: persistence only. They never cross the HTTP boundary; Business works with the records in
// IngredientRecords.cs and the API with the models in IngredientModels.cs.

/// <summary>
/// A canonical ingredient (RP.0.9, AD-03): platform reference data with no owner key. Never hard-deleted: one that is
/// no longer wanted is <see cref="IngredientStatuses.Retired"/>, and a duplicate is <see cref="IngredientStatuses.Merged"/>
/// into the ingredient it duplicates, which then answers for it.
/// </summary>
internal sealed class Ingredient
{
    public Guid Id { get; set; }

    /// <summary>Stable, unique and never changed: the id other products and the shared schema (RP.0.10) may use.</summary>
    public string Key { get; set; } = string.Empty;

    public string Status { get; set; } = IngredientStatuses.Active;

    /// <summary>The ingredient this one was merged into; set only when <see cref="Status"/> is merged.</summary>
    public Guid? MergedIntoId { get; set; }

    /// <summary>The aisle a shopping list puts it in by default; null leaves it to "Other" (RP.5.4).</summary>
    public string? AisleKey { get; set; }

    /// <summary>Moved on by every change, so an edit made from an older read is refused rather than lost.</summary>
    public int Version { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public List<IngredientName> Names { get; set; } = [];

    public List<IngredientSynonym> Synonyms { get; set; } = [];

    public List<IngredientAllergen> Allergens { get; set; } = [];

    public List<IngredientDiet> Diets { get; set; } = [];

    public IngredientDensity? Density { get; set; }

    /// <summary>
    /// How a recipe measures it (RP.2.2, PC-235): one of <c>IngredientMeasures</c> — weighed, by volume or poured — or
    /// null for no answer, which is measured by volume in metric and stays a weight in US units.
    /// </summary>
    public string? Measure { get; set; }

    public List<IngredientNutritionReference> NutritionReferences { get; set; } = [];
}

/// <summary>The ingredient's name in one locale, as an editor wrote it, with its plural (none for a mass noun).</summary>
internal sealed class IngredientName
{
    public Guid IngredientId { get; set; }

    /// <summary>A BCP 47 tag the catalogue supports, e.g. <c>en-US</c>.</summary>
    public string Locale { get; set; } = string.Empty;

    public string Singular { get; set; } = string.Empty;

    public string? Plural { get; set; }
}

/// <summary>Another word for the ingredient in one locale ("courgette" for zucchini), with its plural.</summary>
internal sealed class IngredientSynonym
{
    public Guid Id { get; set; }

    public Guid IngredientId { get; set; }

    public string Locale { get; set; } = string.Empty;

    public string Singular { get; set; } = string.Empty;

    public string? Plural { get; set; }

    /// <summary>The order the editor listed them in.</summary>
    public int Position { get; set; }
}

/// <summary>
/// One word the lookup recognises, in its matching form (<see cref="MatchingForm"/>), and the ingredient it means.
/// Derived from the names and synonyms on every save. Its key is the locale and the matching form, so a word means
/// one ingredient at most and a lookup is never ambiguous; a retired ingredient keeps its words reserved, and a merged
/// one's move to the ingredient it was merged into.
/// </summary>
internal sealed class IngredientLookupKey
{
    public string Locale { get; set; } = string.Empty;

    public string Normalized { get; set; } = string.Empty;

    public Guid IngredientId { get; set; }

    /// <summary>What the word is to its ingredient: <see cref="LookupKinds"/>.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>The word as the editor wrote it.</summary>
    public string Text { get; set; } = string.Empty;
}

/// <summary>
/// What is known about one major food allergen in this ingredient, and where that comes from. There is no row for an
/// allergen nobody has reviewed: that allergen is <i>not confirmed</i>, never "free of" (<c>.claude/rules/recipes.md</c>).
/// Every row names its source; the catalogue refuses an allergen flag without one.
/// </summary>
internal sealed class IngredientAllergen
{
    public Guid IngredientId { get; set; }

    public string AllergenKey { get; set; } = string.Empty;

    /// <summary><see cref="AllergenStatuses"/>.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary><see cref="AllergenSources"/>.</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>What the flag rests on, in words a reviewer can check.</summary>
    public string Citation { get; set; } = string.Empty;
}

/// <summary>
/// Whether the ingredient suits one diet — vegetarian, vegan or gluten-free (RP.1.9) — and what that rests on. There is
/// no row for a diet nobody has answered: the ingredient is <i>not confirmed</i> for it, never "suitable".
/// </summary>
internal sealed class IngredientDiet
{
    public Guid IngredientId { get; set; }

    public string DietKey { get; set; } = string.Empty;

    /// <summary><see cref="DietStatuses"/>.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary><see cref="DietSources"/>.</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>What the answer rests on, in words a reviewer can check.</summary>
    public string Citation { get; set; } = string.Empty;
}

/// <summary>
/// How heavy a volume of the ingredient is, for volume-to-weight conversion (RP.2.2): as the editor entered it — so
/// many grams for an amount of a volume unit — and as grams per millilitre, which the server works out from it.
/// </summary>
internal sealed class IngredientDensity
{
    public Guid IngredientId { get; set; }

    public decimal Grams { get; set; }

    public decimal Amount { get; set; }

    public string UnitKey { get; set; } = string.Empty;

    public decimal GramsPerMillilitre { get; set; }

    /// <summary>Where the figure comes from, e.g. a USDA FoodData Central food and portion.</summary>
    public string Citation { get; set; } = string.Empty;
}

/// <summary>
/// A link from the ingredient to a food in a nutrition database: an integration record, so no provider id sits on the
/// ingredient itself (<c>.claude/rules/external.md</c>). The nutrition prompt decides which source is used.
/// </summary>
internal sealed class IngredientNutritionReference
{
    public Guid IngredientId { get; set; }

    /// <summary>A <see cref="Reference.CatalogVocabulary.NutritionSources"/> key, e.g. <c>usda-fdc</c>.</summary>
    public string Source { get; set; } = string.Empty;

    public string ExternalId { get; set; } = string.Empty;
}

/// <summary>Which version of the starter catalogue has been loaded, so loading it again does nothing.</summary>
internal sealed class StarterImport
{
    public string Version { get; set; } = string.Empty;

    public DateTimeOffset AppliedAt { get; set; }

    public int Added { get; set; }

    /// <summary>Entries left out because an editor's ingredient already had their key or one of their words.</summary>
    public int Skipped { get; set; }
}

/// <summary>A measurement unit, for the density's foreign key; its words are in <see cref="Reference.CatalogVocabulary"/>.</summary>
internal sealed class MeasurementUnitRow
{
    public string Key { get; set; } = string.Empty;

    public string Dimension { get; set; } = string.Empty;

    /// <summary>Grams or millilitres in one of it; null for a count.</summary>
    public decimal? BaseAmount { get; set; }

    public string System { get; set; } = string.Empty;

    public int Position { get; set; }
}

public static class IngredientStatuses
{
    public const string Active = "active";
    public const string Retired = "retired";
    public const string Merged = "merged";

    public static readonly IReadOnlyList<string> All = [Active, Retired, Merged];
}

public static class AllergenStatuses
{
    public const string Contains = "contains";
    public const string DoesNotContain = "does-not-contain";

    /// <summary>Never stored: what an allergen with no row is.</summary>
    public const string NotConfirmed = "not-confirmed";

    public static readonly IReadOnlyList<string> Stored = [Contains, DoesNotContain];
}

public static class DietStatuses
{
    public const string Suitable = "suitable";
    public const string NotSuitable = "not-suitable";

    /// <summary>Never stored: what a diet with no row is.</summary>
    public const string NotConfirmed = "not-confirmed";

    public static readonly IReadOnlyList<string> Stored = [Suitable, NotSuitable];

    /// <summary>
    /// The diets an ingredient is answered for (RP.1.9). Dairy-free is the milk allergen's answer; low-carb, keto and
    /// paleo depend on amounts, not on what an ingredient is; pescatarian is not answered yet.
    /// </summary>
    public static readonly IReadOnlyList<string> Answerable = ["vegetarian", "vegan", "gluten-free"];
}

public static class DietSources
{
    /// <summary>An editor reviewed it and says what the review rests on. The only source a diet answer has.</summary>
    public const string EditorReview = "editor-review";

    public static readonly IReadOnlyList<string> All = [EditorReview];
}

public static class AllergenSources
{
    /// <summary>The food is, or is made from, an allergen the law names (FD&amp;C Act §201(qq)).</summary>
    public const string RegulatoryList = "regulatory-list";

    /// <summary>An editor reviewed it and says what the review rests on.</summary>
    public const string EditorReview = "editor-review";

    public static readonly IReadOnlyList<string> All = [RegulatoryList, EditorReview];
}

public static class LookupKinds
{
    public const string Name = "name";
    public const string NamePlural = "name-plural";
    public const string Synonym = "synonym";
    public const string SynonymPlural = "synonym-plural";

    /// <summary>Never stored: a lookup that matched after one of the fixed English plural rules.</summary>
    public const string Inflection = "inflection";

    /// <summary>The order a word is kept in when two of one ingredient's words have the same matching form.</summary>
    public static int Rank(string kind) => kind switch
    {
        Name => 0,
        NamePlural => 1,
        Synonym => 2,
        _ => 3,
    };
}

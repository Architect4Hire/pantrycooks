namespace PantryCooks.Identity.Domain.Managers.Preferences;

/// <summary>How amounts are shown to this account.</summary>
public enum UnitSystem
{
    /// <summary>Cups, ounces and Fahrenheit.</summary>
    Us,

    /// <summary>Grams, millilitres and Celsius.</summary>
    Metric,
}

/// <summary>How much the person wants a recipe to explain, which ranking and copy may use.</summary>
public enum SkillLevel
{
    Beginner,
    Confident,
    Experienced,
}

/// <summary>
/// The managed terms a preference may name (AC-03). Taxonomy comes from managed terms only, never free text
/// (<c>.claude/rules/recipes.md</c>, "Model principles"), so a key outside these lists is a field error.
/// </summary>
/// <remarks>
/// <para>
/// <strong>This list is in the wrong service on purpose, and temporarily.</strong> Catalog owns
/// <c>DietaryTag</c> and <c>Allergen</c> as platform reference data (<c>.claude/rules/tenancy.md</c>, "Data
/// zones"), and Catalog does not exist until RP.0.9. Preferences cannot wait for it — the account has to be able
/// to say "no peanuts" before there is a recipe to say it about — and the alternative, accepting any slug-shaped
/// key, would let a bad key reach the row and would put the vocabulary in the browser.
/// </para>
/// <para>
/// When Catalog lands: Identity keeps a projection of Catalog's diet and allergen terms, fed by
/// <c>TaxonomyTermChanged</c>, validates against that, and this file is deleted. The stored keys are the slugs
/// Catalog's starter catalogue uses, so no value has to be rewritten.
/// </para>
/// <para>
/// Allergens are the fourteen the EU requires declared, which is a superset of the United States' nine. Nothing
/// here is a medical or allergen guarantee: an allergen the account names is a filter over what PantryCooks can
/// match, and an ingredient of unknown status leaves a recipe <em>not confirmed</em>, never "free of"
/// (<c>.claude/rules/recipes.md</c>, "Diet, allergens, nutrition").
/// </para>
/// </remarks>
public static class PreferenceVocabulary
{
    public static readonly IReadOnlyList<string> Diets =
    [
        "vegetarian",
        "vegan",
        "pescatarian",
        "gluten-free",
        "dairy-free",
        "low-carb",
        "keto",
        "paleo",
        "halal",
        "kosher",
    ];

    public static readonly IReadOnlyList<string> Allergens =
    [
        "milk",
        "eggs",
        "fish",
        "crustaceans",
        "molluscs",
        "tree-nuts",
        "peanuts",
        "wheat",
        "soy",
        "sesame",
        "mustard",
        "celery",
        "lupin",
        "sulphites",
    ];

    /// <summary>The wire spelling of each <see cref="UnitSystem"/>, which the page sends and stores.</summary>
    public static readonly IReadOnlyList<string> UnitSystems = ["us", "metric"];

    /// <summary>The wire spelling of each <see cref="SkillLevel"/>.</summary>
    public static readonly IReadOnlyList<string> SkillLevels = ["beginner", "confident", "experienced"];

    private static readonly HashSet<string> DietKeys = new(Diets, StringComparer.Ordinal);

    private static readonly HashSet<string> AllergenKeys = new(Allergens, StringComparer.Ordinal);

    public static bool IsDiet(string key) => DietKeys.Contains(key);

    public static bool IsAllergen(string key) => AllergenKeys.Contains(key);

    public static string Wire(UnitSystem units) => units == UnitSystem.Metric ? "metric" : "us";

    public static string Wire(SkillLevel skill) => skill switch
    {
        SkillLevel.Confident => "confident",
        SkillLevel.Experienced => "experienced",
        _ => "beginner",
    };

    /// <summary>The unit system a wire value names, or null when it names none.</summary>
    public static UnitSystem? ReadUnitSystem(string value) => value switch
    {
        "us" => UnitSystem.Us,
        "metric" => UnitSystem.Metric,
        _ => null,
    };

    /// <summary>The skill level a wire value names, or null when it names none.</summary>
    public static SkillLevel? ReadSkillLevel(string value) => value switch
    {
        "beginner" => SkillLevel.Beginner,
        "confident" => SkillLevel.Confident,
        "experienced" => SkillLevel.Experienced,
        _ => null,
    };

    /// <summary>
    /// A stored value, which this service wrote and so must be one of the terms. Throws naming the column and
    /// never the value, which is one account's own preference.
    /// </summary>
    public static UnitSystem RequireUnitSystem(string value) =>
        ReadUnitSystem(value) ?? throw Unknown(nameof(AccountPreferences.Units));

    /// <inheritdoc cref="RequireUnitSystem"/>
    public static SkillLevel RequireSkillLevel(string value) =>
        ReadSkillLevel(value) ?? throw Unknown(nameof(AccountPreferences.Skill));

    private static InvalidOperationException Unknown(string column) =>
        new($"{nameof(AccountPreferences)}.{column} holds a value that is not one of its managed terms.");
}

/// <summary>
/// The limits the preferences form and its validation share. Numbers live here, never in a controller or a
/// template.
/// </summary>
public static class PreferencePolicy
{
    /// <summary>Lines of "I'd rather not eat this" one account may keep.</summary>
    public const int MaxDislikes = 30;

    public const int DislikeMaxLength = 80;

    /// <summary>People an account says it usually cooks for. One is a household of one, twenty is a wedding.</summary>
    public const int MinHouseholdSize = 1;

    public const int MaxHouseholdSize = 20;

    public const int StoreNameMaxLength = 100;
}

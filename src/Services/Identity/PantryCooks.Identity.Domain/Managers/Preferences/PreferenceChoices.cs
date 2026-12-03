namespace PantryCooks.Identity.Domain.Managers.Preferences;

/// <summary>One answer a preference may take: its stable key, and the words a page shows for it.</summary>
internal sealed record PreferenceChoice(string Key, string Label);

/// <summary>
/// What a preference may say (AC-03, RP.0.7). The keys are stable: they are stored, travel in the API and will be the
/// keys Catalog's diet and allergen terms take when RP.0.9 builds them, so nothing stored here is migrated then.
/// Renaming one is a breaking change; adding one is not.
/// </summary>
/// <remarks>
/// The allergens are the nine major food allergens of US law (FALCPA, with sesame added by the FASTER Act), US
/// first as NF-12 sets the launch. Diets are labels a person chooses for themselves, never advice
/// (<c>.claude/rules/ai.md</c>, "Food-domain guardrails").
/// </remarks>
internal static class PreferenceChoices
{
    public static readonly IReadOnlyList<PreferenceChoice> Diets =
    [
        new("vegetarian", "Vegetarian"),
        new("vegan", "Vegan"),
        new("pescatarian", "Pescatarian"),
        new("gluten-free", "Gluten-free"),
        new("dairy-free", "Dairy-free"),
        new("low-carb", "Low-carb"),
        new("keto", "Keto"),
        new("paleo", "Paleo"),
    ];

    public static readonly IReadOnlyList<PreferenceChoice> Allergens =
    [
        new("milk", "Milk"),
        new("eggs", "Eggs"),
        new("fish", "Fish"),
        new("crustacean-shellfish", "Crustacean shellfish"),
        new("tree-nuts", "Tree nuts"),
        new("peanuts", "Peanuts"),
        new("wheat", "Wheat"),
        new("soybeans", "Soybeans"),
        new("sesame", "Sesame"),
    ];

    public static readonly IReadOnlyList<PreferenceChoice> SkillLevels =
    [
        new("beginner", "Beginner"),
        new("intermediate", "Intermediate"),
        new("advanced", "Advanced"),
    ];

    public const string UsUnits = "us";

    public static readonly IReadOnlyList<PreferenceChoice> UnitSystems =
    [
        new(UsUnits, "US"),
        new("metric", "Metric"),
    ];

    public const int MaxDislikes = 30;

    public const int DislikeMaxLength = 60;

    public const int MinHouseholdSize = 1;

    public const int MaxHouseholdSize = 12;
}

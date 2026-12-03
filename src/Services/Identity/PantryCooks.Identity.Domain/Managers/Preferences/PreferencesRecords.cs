namespace PantryCooks.Identity.Domain.Managers.Preferences;

// What the layers below the facade pass each other. None of these leaves the service.

/// <summary>An account's preferences, checked and in canonical order.</summary>
internal sealed record PreferencesRecord(
    Guid AccountId,
    IReadOnlyList<string> Diets,
    IReadOnlyList<string> Allergens,
    IReadOnlyList<string> Dislikes,
    string? SkillLevel,
    string UnitSystem,
    int? HouseholdSize,
    int Version);

internal enum PreferencesSaveStatus
{
    Saved,

    /// <summary>The version the save was made from is not the latest; nothing was written.</summary>
    Stale,

    /// <summary>The account was erased while the save was under way; nothing was written.</summary>
    AccountGone,
}

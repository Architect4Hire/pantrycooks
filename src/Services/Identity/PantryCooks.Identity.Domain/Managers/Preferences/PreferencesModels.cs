using PantryCooks.BuildingBlocks.Problems;

namespace PantryCooks.Identity.Domain.Managers.Preferences;

// ViewModel: HTTP input. Every field is nullable and checked in Business, so a missing one is a field error with the
// operation's own code. A save replaces the whole record, so the three lists must each be sent, even empty: an
// omitted allergen list is refused, never read as "no allergens".

/// <summary>The whole preferences record, as the page sends it, with the <see cref="Version"/> it was read at.</summary>
public sealed record SavePreferencesViewModel(
    int? Version,
    IReadOnlyList<string?>? Diets,
    IReadOnlyList<string?>? Allergens,
    IReadOnlyList<string?>? Dislikes,
    string? SkillLevel,
    string? UnitSystem,
    int? HouseholdSize);

// ServiceModels: application output.

/// <summary>
/// The signed-in account's preferences. <see cref="Version"/> 0 means none has been saved yet, and the rest are the
/// defaults: nothing chosen, US units.
/// </summary>
public sealed record PreferencesServiceModel(
    int Version,
    IReadOnlyList<string> Diets,
    IReadOnlyList<string> Allergens,
    IReadOnlyList<string> Dislikes,
    string? SkillLevel,
    string UnitSystem,
    int? HouseholdSize);

/// <summary>One answer a preference may take.</summary>
public sealed record PreferenceChoiceServiceModel(string Key, string Label);

/// <summary>Everything a preference may say, with the limits a page shows before the server refuses.</summary>
public sealed record PreferenceChoicesServiceModel(
    IReadOnlyList<PreferenceChoiceServiceModel> Diets,
    IReadOnlyList<PreferenceChoiceServiceModel> Allergens,
    IReadOnlyList<PreferenceChoiceServiceModel> SkillLevels,
    IReadOnlyList<PreferenceChoiceServiceModel> UnitSystems,
    int MaxDislikes,
    int DislikeMaxLength,
    int MinHouseholdSize,
    int MaxHouseholdSize);

public static class PreferencesErrorCodes
{
    public const string Invalid = "account.preferences.invalid";

    /// <summary>
    /// Diets or allergens were sent while the account has not agreed to <c>sensitive-preferences</c> (RP.0.8). Nothing
    /// was saved; record the consent, then save again.
    /// </summary>
    public const string ConsentRequired = "account.preferences.consent_required";

    /// <summary>
    /// The save was made from a version that is no longer the latest: another tab or device saved first. Nothing was
    /// written; read again, and the page keeps what the person typed.
    /// </summary>
    [RetryAdvice(ProblemRetry.Reread)]
    public const string Stale = "account.preferences.stale.conflict";
}

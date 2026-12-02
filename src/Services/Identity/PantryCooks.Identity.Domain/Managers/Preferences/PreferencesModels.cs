using PantryCooks.BuildingBlocks.Problems;

namespace PantryCooks.Identity.Domain.Managers.Preferences;

// ViewModel: HTTP input. Every field is nullable and checked in Business, so a missing field is a field error with
// the operation's own code rather than a framework 400.

/// <summary>
/// The whole preferences record as the page submits it (<c>PUT</c> replaces; there is no partial update, because
/// the page shows and sends all of it).
/// </summary>
/// <param name="Version">
/// The version the page read. Empty or absent means "I am saving for the first time"; anything else must match
/// what is stored or the save is refused as stale.
/// </param>
public sealed record SavePreferencesViewModel(
    IReadOnlyList<string>? Diets,
    IReadOnlyList<string>? Allergens,
    IReadOnlyList<string>? Dislikes,
    string? Units,
    string? Skill,
    int? HouseholdSize,
    string? DefaultStoreName,
    string? Version);

// ServiceModels: application output.

/// <summary>
/// One account's preferences, as that account may see them, together with the terms it may pick from. The list
/// travels with the record so the page makes one read and holds no vocabulary of its own; when Catalog owns the
/// terms (RP.0.9) it is filled from Identity's projection of them and nothing about this shape changes.
/// </summary>
/// <param name="Version">
/// Opaque to the browser: it is read, kept, and sent back with the next save. Empty until the first save.
/// </param>
public sealed record PreferencesServiceModel(
    IReadOnlyList<string> Diets,
    IReadOnlyList<string> Allergens,
    IReadOnlyList<string> Dislikes,
    string Units,
    string Skill,
    int? HouseholdSize,
    string? DefaultStoreName,
    string Version,
    DateTimeOffset? UpdatedAt,
    PreferenceOptionsServiceModel Options);

/// <summary>The terms and limits the form draws itself from.</summary>
public sealed record PreferenceOptionsServiceModel(
    IReadOnlyList<string> Diets,
    IReadOnlyList<string> Allergens,
    IReadOnlyList<string> Units,
    IReadOnlyList<string> SkillLevels,
    int MaxDislikes,
    int DislikeMaxLength,
    int MinHouseholdSize,
    int MaxHouseholdSize,
    int StoreNameMaxLength)
{
    public static readonly PreferenceOptionsServiceModel Current = new(
        PreferenceVocabulary.Diets,
        PreferenceVocabulary.Allergens,
        PreferenceVocabulary.UnitSystems,
        PreferenceVocabulary.SkillLevels,
        PreferencePolicy.MaxDislikes,
        PreferencePolicy.DislikeMaxLength,
        PreferencePolicy.MinHouseholdSize,
        PreferencePolicy.MaxHouseholdSize,
        PreferencePolicy.StoreNameMaxLength);
}

/// <summary>
/// Stable error codes for the preferences routes (<c>.claude/rules/api-contract.md</c>, "Shapes"). A client
/// branches on them, so renaming one is a breaking change.
/// </summary>
public static class PreferencesErrorCodes
{
    /// <summary>A term outside the managed list, a size out of range, or a line too long. Field errors say which.</summary>
    public const string Invalid = "account.preferences.invalid";

    /// <summary>
    /// The version sent is not the stored one: the record was saved somewhere else — the same account's other tab
    /// or device — since this page read it. Nothing is written, and reading again is what cures it.
    /// </summary>
    [RetryAdvice(ProblemRetry.Reread)]
    public const string Conflict = "account.preferences.conflict";
}

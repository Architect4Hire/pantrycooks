using System.Globalization;
using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Identity.Domain.Data;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.Consent;
using PantryCooks.Identity.Domain.Managers.Preferences;

namespace PantryCooks.Identity.Domain.Business;

/// <summary>
/// The preference rules (AC-03): which answers exist, what a valid save is, that a save made from an old read is
/// refused rather than overwriting a newer one, and that diets and allergens are kept only with the account's explicit
/// consent to <c>sensitive-preferences</c> (RP.0.8, NF-09).
/// </summary>
/// <remarks>
/// Nothing here logs a diet, an allergen or a dislike, or echoes one in an error (NF-09): a refusal names the field
/// and the rule, never the value.
/// </remarks>
internal interface IPreferencesBusiness
{
    Task<OperationResult<PreferencesServiceModel>> GetAsync(Guid accountId, CancellationToken cancellationToken);

    Task<OperationResult<PreferencesServiceModel>> SaveAsync(Guid accountId, SavePreferencesViewModel input, CancellationToken cancellationToken);

    PreferenceChoicesServiceModel Choices();
}

internal sealed class PreferencesBusiness(IPreferencesDataLayer data, IClock clock, ILogger<PreferencesBusiness> logger) : IPreferencesBusiness
{
    private const string InvalidRequestMessage = "Check the highlighted fields.";
    private const string ConsentRequiredMessage =
        "To keep your diets and allergies, agree to PantryCooks storing them first. Your other preferences can be saved without it.";

    private const string StaleMessage =
        "Your preferences were changed somewhere else since this page loaded. Load them again, then make your change.";

    private static readonly PreferencesServiceModel Defaults =
        new(0, [], [], [], SkillLevel: null, PreferenceChoices.UsUnits, HouseholdSize: null);

    public async Task<OperationResult<PreferencesServiceModel>> GetAsync(Guid accountId, CancellationToken cancellationToken)
    {
        if (await data.FindAsync(accountId, cancellationToken).ConfigureAwait(false) is { } saved)
        {
            return ToServiceModel(saved);
        }

        return await data.AccountExistsAsync(accountId, cancellationToken).ConfigureAwait(false) ? Defaults : AccountNotFound();
    }

    public async Task<OperationResult<PreferencesServiceModel>> SaveAsync(
        Guid accountId, SavePreferencesViewModel input, CancellationToken cancellationToken)
    {
        var errors = new List<(string Field, string Message)>();

        if (input.Version is not { } version || version < 0)
        {
            errors.Add(("version", "Load your preferences again, then make your change."));
            version = 0;
        }

        var diets = Keys(errors, "diets", input.Diets, PreferenceChoices.Diets, "Choose diets from the list.", "Say which diets you follow, or none.");
        var allergens = Keys(errors, "allergens", input.Allergens, PreferenceChoices.Allergens,
            "Choose allergens from the list.", "Say which allergens to avoid, or none.");
        var dislikes = Dislikes(errors, input.Dislikes);

        var skillLevel = input.SkillLevel?.Trim();
        if (string.IsNullOrEmpty(skillLevel))
        {
            skillLevel = null;
        }
        else if (!PreferenceChoices.SkillLevels.Any(choice => choice.Key == skillLevel))
        {
            errors.Add(("skillLevel", "Choose a skill level from the list."));
        }

        var unitSystem = input.UnitSystem?.Trim() ?? string.Empty;
        if (!PreferenceChoices.UnitSystems.Any(choice => choice.Key == unitSystem))
        {
            errors.Add(("unitSystem", "Choose US or metric units."));
        }

        if (input.HouseholdSize is { } size
            && (size < PreferenceChoices.MinHouseholdSize || size > PreferenceChoices.MaxHouseholdSize))
        {
            errors.Add(("householdSize",
                $"Choose between {PreferenceChoices.MinHouseholdSize} and {PreferenceChoices.MaxHouseholdSize} people."));
        }

        if (errors.Count > 0)
        {
            return Invalid(errors);
        }

        if (!await data.AccountExistsAsync(accountId, cancellationToken).ConfigureAwait(false))
        {
            return AccountNotFound();
        }

        // Diets and allergens can be health data: kept only while the account's current answer is yes. Clearing them
        // needs no consent, so a person can always take them back out.
        if ((diets.Count > 0 || allergens.Count > 0)
            && ConsentPurposes.Find(ConsentPurposes.SensitivePreferences)!
                .StateOf(await data.SensitiveConsentAsync(accountId, cancellationToken).ConfigureAwait(false)) != ConsentStates.Granted)
        {
            return OperationError.Of(PreferencesErrorCodes.ConsentRequired, ConsentRequiredMessage);
        }

        var record = new PreferencesRecord(accountId, diets, allergens, dislikes, skillLevel, unitSystem, input.HouseholdSize, version + 1);
        var status = await data.SaveAsync(record, version, clock.UtcNow, cancellationToken).ConfigureAwait(false);
        if (status == PreferencesSaveStatus.AccountGone)
        {
            return AccountNotFound();
        }

        if (status == PreferencesSaveStatus.Stale)
        {
            logger.LogInformation("A preferences save for account {AccountId} was made from version {Version}, which is no longer the latest.",
                accountId, version);
            return OperationError.Of(PreferencesErrorCodes.Stale, StaleMessage);
        }

        logger.LogInformation("Saved preferences for account {AccountId} at version {Version}.", accountId, record.Version);
        return ToServiceModel(record);
    }

    public PreferenceChoicesServiceModel Choices() => new(
        Map(PreferenceChoices.Diets),
        Map(PreferenceChoices.Allergens),
        Map(PreferenceChoices.SkillLevels),
        Map(PreferenceChoices.UnitSystems),
        PreferenceChoices.MaxDislikes,
        PreferenceChoices.DislikeMaxLength,
        PreferenceChoices.MinHouseholdSize,
        PreferenceChoices.MaxHouseholdSize);

    /// <summary>
    /// Known keys only, each once, in the vocabulary's own order, so two saves that choose the same things store the
    /// same list. A missing list is an error: a save replaces the record, and no list is ever cleared by omission.
    /// </summary>
    private static List<string> Keys(
        List<(string, string)> errors, string field, IReadOnlyList<string?>? given,
        IReadOnlyList<PreferenceChoice> vocabulary, string unknownMessage, string missingMessage)
    {
        if (given is null)
        {
            errors.Add((field, missingMessage));
            return [];
        }

        var chosen = given.Select(key => key?.Trim()).ToHashSet(StringComparer.Ordinal);
        if (chosen.Any(key => key is null || !vocabulary.Any(choice => choice.Key == key)))
        {
            errors.Add((field, unknownMessage));
            return [];
        }

        return [.. vocabulary.Where(choice => chosen.Contains(choice.Key)).Select(choice => choice.Key)];
    }

    /// <summary>The person's own words, trimmed, each once (ignoring case), in the order given.</summary>
    private static List<string> Dislikes(List<(string, string)> errors, IReadOnlyList<string?>? given)
    {
        if (given is null)
        {
            errors.Add(("dislikes", "Say what you would rather not eat, or nothing."));
            return [];
        }

        var kept = new List<string>();
        foreach (var raw in given)
        {
            var dislike = raw?.Trim() ?? string.Empty;
            if (dislike.Length == 0)
            {
                errors.Add(("dislikes", "Remove the empty entry."));
                return [];
            }

            if (dislike.Length > PreferenceChoices.DislikeMaxLength)
            {
                errors.Add(("dislikes", $"Keep each one to {PreferenceChoices.DislikeMaxLength} characters."));
                return [];
            }

            // Control and format characters (a right-to-left override, a zero-width space), as display names refuse.
            if (dislike.Any(character => char.IsControl(character)
                || char.GetUnicodeCategory(character) == UnicodeCategory.Format))
            {
                errors.Add(("dislikes", "Use letters, numbers and ordinary punctuation."));
                return [];
            }

            if (!kept.Contains(dislike, StringComparer.OrdinalIgnoreCase))
            {
                kept.Add(dislike);
            }
        }

        if (kept.Count > PreferenceChoices.MaxDislikes)
        {
            errors.Add(("dislikes", $"List at most {PreferenceChoices.MaxDislikes}."));
            return [];
        }

        return kept;
    }

    private static List<PreferenceChoiceServiceModel> Map(IReadOnlyList<PreferenceChoice> choices) =>
        [.. choices.Select(choice => new PreferenceChoiceServiceModel(choice.Key, choice.Label))];

    private static PreferencesServiceModel ToServiceModel(PreferencesRecord record) =>
        new(record.Version, record.Diets, record.Allergens, record.Dislikes, record.SkillLevel, record.UnitSystem, record.HouseholdSize);

    private static OperationError AccountNotFound() =>
        OperationError.Of(AccountErrorCodes.AccountNotFound, "This account no longer exists.");

    private static OperationError Invalid(IEnumerable<(string Field, string Message)> errors) =>
        new(PreferencesErrorCodes.Invalid, InvalidRequestMessage, errors
            .GroupBy(error => error.Field, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(error => error.Message).ToArray(), StringComparer.Ordinal));
}

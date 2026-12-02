using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Identity.Domain.Data;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.Preferences;

namespace PantryCooks.Identity.Domain.Business;

/// <summary>
/// What a valid preferences record is (AC-03), and the rules about the sensitive parts of it (NF-09).
/// </summary>
/// <remarks>
/// <para>
/// <strong>Nothing here is logged.</strong> There is no logger in this class, and that is deliberate rather than
/// incidental: a diet, an allergen and a disliked ingredient are sensitive, and a refusal says which field was
/// wrong without repeating what was in it. A field error names the field and the rule, never the value.
/// </para>
/// <para>
/// <strong>No event is published.</strong> <c>.claude/rules/services.md</c> names
/// <c>AccountPreferencesChanged</c> among Identity's events, but there is no consumer yet and the Service Bus
/// emulator refuses a topic with no subscription, so <c>identity-events</c> cannot be declared until one exists
/// (PC-18, <c>docs/architecture-decisions/rp-0-2-solution-skeleton.md</c>). When it is, the event carries the
/// units, the skill level and the household size — never a diet, an allergen or a dislike, which only Identity,
/// Household (with consent) and AI (per call) may ever hold.
/// </para>
/// </remarks>
internal interface IPreferencesBusiness
{
    Task<OperationResult<PreferencesServiceModel>> GetAsync(Guid accountId, CancellationToken cancellationToken);

    Task<OperationResult<PreferencesServiceModel>> SaveAsync(
        Guid accountId, SavePreferencesViewModel input, CancellationToken cancellationToken);
}

internal sealed class PreferencesBusiness(IPreferencesDataLayer data, IClock clock) : IPreferencesBusiness
{
    private const string InvalidRequestMessage = "Check the highlighted fields.";

    /// <summary>
    /// Said for a list the body left out. "Empty if you have none" matters: the client has to state the absence
    /// rather than leave it to be inferred.
    /// </summary>
    private const string SendTheList = "Send this list with every save; send it empty if there is nothing in it.";

    private const string StaleMessage =
        "Your preferences were saved somewhere else since this page read them. Reload to see the latest, then make your changes again.";

    public async Task<OperationResult<PreferencesServiceModel>> GetAsync(Guid accountId, CancellationToken cancellationToken) =>
        await data.ReadAsync(accountId, cancellationToken).ConfigureAwait(false) is { } preferences
            ? ToServiceModel(preferences)
            : AccountGone();

    public async Task<OperationResult<PreferencesServiceModel>> SaveAsync(
        Guid accountId, SavePreferencesViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var errors = new List<(string Field, string Message)>();

        // A PUT replaces, so every part of the record must be in the body. A missing list read as "none" would
        // let a client that left `allergens` out quietly clear the account's allergens — absence inferred as
        // absence of an allergen, which `.claude/rules/recipes.md` forbids outright.
        var diets = ManagedTerms(errors, "diets", input.Diets, PreferenceVocabulary.IsDiet, "diet");
        var allergens = ManagedTerms(errors, "allergens", input.Allergens, PreferenceVocabulary.IsAllergen, "allergen");
        var dislikes = Dislikes(errors, input.Dislikes);
        var units = UnitsOf(errors, input.Units);
        var skill = SkillOf(errors, input.Skill);
        var householdSize = HouseholdSizeOf(errors, input.HouseholdSize);
        var store = StoreNameOf(errors, input.DefaultStoreName);

        if (!TryReadVersion(input.Version, out var readVersion))
        {
            errors.Add(("version", "Reload the page and try again."));
        }

        if (errors.Count > 0)
        {
            return Invalid(errors);
        }

        var now = clock.UtcNow;
        var record = new AccountPreferences
        {
            AccountId = accountId,
            Diets = diets,
            Allergens = allergens,
            Dislikes = dislikes,
            Units = units,
            Skill = skill,
            HouseholdSize = householdSize,
            DefaultStoreName = store,

            // A new version every save, so the next one is checked against this one.
            Version = Guid.CreateVersion7(now),
            UpdatedAt = now,
        };

        return await data.ReplaceAsync(record, readVersion, cancellationToken).ConfigureAwait(false) switch
        {
            PreferencesSaveStatus.Saved => ToServiceModel(record),
            PreferencesSaveStatus.Stale => OperationError.Of(PreferencesErrorCodes.Conflict, StaleMessage),
            PreferencesSaveStatus.AccountMissing => AccountGone(),
            var status => throw new InvalidOperationException($"Unhandled preferences save status {status}."),
        };
    }

    /// <summary>
    /// A set of managed terms: trimmed, de-duplicated, order kept. A term outside the list is refused by name of
    /// the field, and the refusal does not repeat the term — a bad key is still the person's own diet or allergen.
    /// </summary>
    private static List<string> ManagedTerms(
        List<(string, string)> errors, string field, IReadOnlyList<string>? sent, Func<string, bool> isManaged, string noun)
    {
        if (sent is null)
        {
            errors.Add((field, SendTheList));
            return [];
        }

        var kept = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var unknown = 0;

        foreach (var term in sent)
        {
            var trimmed = (term ?? string.Empty).Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }

            if (!isManaged(trimmed))
            {
                unknown++;
                continue;
            }

            if (seen.Add(trimmed))
            {
                kept.Add(trimmed);
            }
        }

        if (unknown > 0)
        {
            errors.Add((field, $"Choose from the {noun} list. Reload the page if it looks out of date."));
        }

        return kept;
    }

    /// <summary>Free text until Catalog can resolve a line: trimmed, de-duplicated case-insensitively, capped.</summary>
    private static List<string> Dislikes(List<(string, string)> errors, IReadOnlyList<string>? sent)
    {
        if (sent is null)
        {
            errors.Add(("dislikes", SendTheList));
            return [];
        }

        var kept = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var tooLong = false;
        var refused = false;

        foreach (var line in sent)
        {
            var trimmed = (line ?? string.Empty).Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }

            if (trimmed.Length > PreferencePolicy.DislikeMaxLength)
            {
                tooLong = true;
                continue;
            }

            // A control or format character would let a line read one way here and another elsewhere (RP.0.5's
            // display-name rule, for the same reason).
            if (trimmed.Any(character => char.IsControl(character)
                || char.GetUnicodeCategory(character) == System.Globalization.UnicodeCategory.Format))
            {
                refused = true;
                continue;
            }

            if (seen.Add(trimmed))
            {
                kept.Add(trimmed);
            }
        }

        if (tooLong)
        {
            errors.Add(("dislikes", $"Keep each ingredient to {PreferencePolicy.DislikeMaxLength} characters."));
        }

        if (refused)
        {
            errors.Add(("dislikes", "Use letters, numbers, spaces and punctuation only."));
        }

        if (kept.Count > PreferencePolicy.MaxDislikes)
        {
            errors.Add(("dislikes", $"Keep this to {PreferencePolicy.MaxDislikes} ingredients."));
            return [.. kept.Take(PreferencePolicy.MaxDislikes)];
        }

        return kept;
    }

    private static UnitSystem UnitsOf(List<(string, string)> errors, string? sent)
    {
        var value = (sent ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            errors.Add(("units", "Choose US or metric."));
            return UnitSystem.Us;
        }

        if (PreferenceVocabulary.ReadUnitSystem(value) is { } units)
        {
            return units;
        }

        errors.Add(("units", "Choose US or metric."));
        return UnitSystem.Us;
    }

    private static SkillLevel SkillOf(List<(string, string)> errors, string? sent)
    {
        var value = (sent ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            errors.Add(("skill", "Choose one of the levels listed."));
            return SkillLevel.Beginner;
        }

        if (PreferenceVocabulary.ReadSkillLevel(value) is { } skill)
        {
            return skill;
        }

        errors.Add(("skill", "Choose one of the levels listed."));
        return SkillLevel.Beginner;
    }

    private static int? HouseholdSizeOf(List<(string, string)> errors, int? sent)
    {
        if (sent is null)
        {
            return null;
        }

        if (sent is >= PreferencePolicy.MinHouseholdSize and <= PreferencePolicy.MaxHouseholdSize)
        {
            return sent;
        }

        errors.Add(("householdSize",
            $"Enter a number between {PreferencePolicy.MinHouseholdSize} and {PreferencePolicy.MaxHouseholdSize}, or leave it empty."));
        return null;
    }

    private static string? StoreNameOf(List<(string, string)> errors, string? sent)
    {
        var value = (sent ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            return null;
        }

        if (value.Length > PreferencePolicy.StoreNameMaxLength)
        {
            errors.Add(("defaultStoreName", $"Use at most {PreferencePolicy.StoreNameMaxLength} characters."));
            return null;
        }

        if (value.Any(character => char.IsControl(character)
            || char.GetUnicodeCategory(character) == System.Globalization.UnicodeCategory.Format))
        {
            errors.Add(("defaultStoreName", "Use letters, numbers, spaces and punctuation only."));
            return null;
        }

        return value;
    }

    /// <summary>An absent or empty version is a first save; anything else must be a version this service made.</summary>
    private static bool TryReadVersion(string? sent, out Guid version)
    {
        var value = (sent ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            version = Guid.Empty;
            return true;
        }

        return Guid.TryParseExact(value, "D", out version);
    }

    private static PreferencesServiceModel ToServiceModel(AccountPreferences preferences) => new(
        preferences.Diets,
        preferences.Allergens,
        preferences.Dislikes,
        PreferenceVocabulary.Wire(preferences.Units),
        PreferenceVocabulary.Wire(preferences.Skill),
        preferences.HouseholdSize,
        preferences.DefaultStoreName,
        preferences.Version == Guid.Empty ? string.Empty : preferences.Version.ToString("D"),
        preferences.Version == Guid.Empty ? null : preferences.UpdatedAt,
        PreferenceOptionsServiceModel.Current);

    private static OperationError AccountGone() =>
        OperationError.Of(AccountErrorCodes.AccountNotFound, "This account no longer exists.");

    private static OperationError Invalid(IEnumerable<(string Field, string Message)> errors) =>
        new(PreferencesErrorCodes.Invalid, InvalidRequestMessage, errors
            .GroupBy(error => error.Field, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(error => error.Message).ToArray(), StringComparer.Ordinal));
}

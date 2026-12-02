namespace PantryCooks.Identity.Domain.Managers.Preferences;

/// <summary>
/// One account's preferences (AC-03): how it wants amounts shown, how much a recipe should explain, the diets and
/// allergens it cooks around, ingredients it would rather avoid, how many it cooks for, and the shop it usually
/// buys from.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Account-owned</strong> (<c>.claude/rules/tenancy.md</c>, "Data zones"): the owner key is the primary
/// key, so every read is already keyed by the account the session named and there is no query a missing filter
/// could widen. Identity holds no global query filter for the same reason its accounts do not — nothing here
/// lists more than one account's rows.
/// </para>
/// <para>
/// <strong>Diets and allergens are sensitive</strong> (NF-09). They may be held by Identity (the account's own),
/// by Household with that member's consent, and by AI for the length of one call
/// (<c>.claude/rules/tenancy.md</c>, "Ownership across services"). They are never logged, never put in a URL,
/// never sent to an ad, analytics or grocery partner, and no event carries them.
/// </para>
/// <para>
/// The three sets are stored as JSON columns rather than child tables: the record is read and written whole by
/// one replace, nothing queries an account by its diet, and RP.0.8's erasure then has one table to name.
/// </para>
/// </remarks>
public sealed class AccountPreferences
{
    /// <summary>The account these belong to: the primary key, set server-side from the session.</summary>
    public Guid AccountId { get; set; }

    /// <summary>Managed diet keys (<see cref="PreferenceVocabulary.Diets"/>). Sensitive.</summary>
    public List<string> Diets { get; set; } = [];

    /// <summary>Managed allergen keys (<see cref="PreferenceVocabulary.Allergens"/>). Sensitive.</summary>
    public List<string> Allergens { get; set; } = [];

    /// <summary>
    /// Ingredients the person would rather not eat, in their own words. Free text until Catalog (RP.0.9) can
    /// resolve a line to a canonical ingredient; a dislike is a preference, never a safety constraint.
    /// </summary>
    public List<string> Dislikes { get; set; } = [];

    public UnitSystem Units { get; set; }

    public SkillLevel Skill { get; set; }

    /// <summary>
    /// How many people this account usually cooks for, as it says itself. Not the size of a household: shared
    /// households and their membership are the Household service's (RP.5.1).
    /// </summary>
    public int? HouseholdSize { get; set; }

    /// <summary>
    /// The shop the person usually buys from, in their own words. Free text until Commerce owns grocery partners
    /// and their stores; a store is then an integration record, never a column on this one
    /// (<c>.claude/rules/external.md</c>).
    /// </summary>
    public string? DefaultStoreName { get; set; }

    /// <summary>
    /// Re-stamped on every save and sent to the browser, so a form opened in two tabs cannot have the older tab
    /// silently overwrite the newer one (<c>.claude/rules/api-contract.md</c>, "Shapes"). A <c>Guid</c> rather
    /// than a <c>rowversion</c>, so the same check runs on SQL Server and on the tests' SQLite.
    /// </summary>
    public Guid Version { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>What an account that has never saved any preference reads as.</summary>
    public static AccountPreferences Default(Guid accountId) => new()
    {
        AccountId = accountId,
        Units = UnitSystem.Us,
        Skill = SkillLevel.Beginner,
        Version = Guid.Empty,
    };
}

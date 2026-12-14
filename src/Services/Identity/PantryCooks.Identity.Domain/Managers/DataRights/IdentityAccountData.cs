using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Persistence.Audit;

namespace PantryCooks.Identity.Domain.Managers.DataRights;

/// <summary>
/// Every table in the <c>identity</c> schema, with what an account's deletion does to it and what its data export
/// carries (RP.0.8, AC-05). <c>AccountDataCoverageTests</c> fails when a table the context maps is missing, when
/// account data is listed as none, or when an exported table's columns are not all accounted for — so a new table is
/// put here, and into the erasure and the archive, in the change that adds it.
/// </summary>
public static class IdentityAccountData
{
    public const string AccountFile = "identity/account.json";
    public const string PreferencesFile = "identity/preferences.json";
    public const string ConsentFile = "identity/consent-history.json";
    public const string ExportsFile = "identity/data-exports.json";

    private const string InternalId = "An internal identifier, meaningful only inside PantryCooks.";
    private const string Security = "Security material that protects the account; it says nothing the person gave us.";

    public static IReadOnlyList<AccountDataTable> Tables { get; } =
    [
        new("Accounts", AccountErasure.Delete, "The account itself; deleting it frees the address to sign up again.")
        {
            ExportFile = AccountFile,
            ExportedColumns = ["Email", "DisplayName", "EmailConfirmed", "CreatedAt"],
            WithheldColumns = new Dictionary<string, string>
            {
                ["Id"] = InternalId,
                ["ExternalAccountId"] = "Reserved for linking another Pantry product; no route carries it (PC-40).",
                ["UserName"] = "The same as the email address, which is exported.",
                ["NormalizedUserName"] = "The email address in capitals, for lookups.",
                ["NormalizedEmail"] = "The email address in capitals, for lookups.",
                ["PasswordHash"] = Security,
                ["SecurityStamp"] = Security,
                ["ConcurrencyStamp"] = Security,
                ["LockoutEnd"] = Security,
                ["LockoutEnabled"] = Security,
                ["AccessFailedCount"] = Security,
                ["PhoneNumber"] = "Never collected (local accounts by email only, PC-31).",
                ["PhoneNumberConfirmed"] = "Never collected (local accounts by email only, PC-31).",
                ["TwoFactorEnabled"] = "Never used (no MFA, PC-32).",
                ["ConfirmationLinkSentAt"] = "Bookkeeping that limits how often a link is emailed.",
                ["ResetLinkSentAt"] = "Bookkeeping that limits how often a link is emailed.",
                ["AnalyticsConsentVersion"] = "The current answer to the analytics purpose, which consent-history.json carries in full (PC-74).",
                ["AnalyticsConsentGranted"] = "The current answer to the analytics purpose, which consent-history.json carries in full (PC-74).",
            },
        },
        new("AccountRoles", AccountErasure.Delete, "Which platform roles the account held.")
        {
            ExportFile = AccountFile,
            ExportedColumns = ["RoleId"],
            WithheldColumns = new Dictionary<string, string> { ["UserId"] = InternalId },
        },
        new("AccountPreferences", AccountErasure.Delete, "Diets, allergens, dislikes and cooking preferences (RP.0.7).")
        {
            ExportFile = PreferencesFile,
            ExportedColumns = ["Diets", "Allergens", "Dislikes", "SkillLevel", "UnitSystem", "HouseholdSize", "UpdatedAt"],
            WithheldColumns = new Dictionary<string, string>
            {
                ["AccountId"] = InternalId,
                ["Version"] = "A counter that stops two saves overwriting each other.",
            },
        },
        new("ConsentRecords", AccountErasure.Delete, "Every consent decision; the proof is not kept for an account that no longer exists.")
        {
            ExportFile = ConsentFile,
            ExportedColumns = ["Purpose", "Version", "Granted", "Source", "RecordedAt"],
            WithheldColumns = new Dictionary<string, string> { ["Id"] = InternalId, ["AccountId"] = InternalId },
        },
        new("DataExports", AccountErasure.Delete, "When the account asked for its data.")
        {
            ExportFile = ExportsFile,
            ExportedColumns = ["RequestedAt", "ExpiresAt"],
            WithheldColumns = new Dictionary<string, string> { ["Id"] = InternalId, ["AccountId"] = InternalId },
        },
        new("AccountDeletions", AccountErasure.Retain,
            "The tombstone: the opaque account id and when it was erased, nothing personal. It shows the erasure was done "
            + "and is what other services' erasure answers are matched to.")
        {
            NotExportedBecause = "Written as the account is erased; there is no account left to export it to.",
        },
        new("AccountDeletionAcknowledgements", AccountErasure.Retain,
            "Which services have answered a deletion (PC-53): the opaque account id, a service's name and an instant. "
            + "Kept with the tombstone, for the same reason — it is the record that the erasure was carried out "
            + "everywhere, and holds nothing about the person.")
        {
            NotExportedBecause = "Written as other services finish erasing; there is no account left to export it to.",
        },
        new("Roles", AccountErasure.NotAccountData, "The four platform roles: reference data."),
        new("DataProtectionKeys", AccountErasure.NotAccountData, "The key ring email links are protected with."),
        .. AdminAuditDataErasure.Tables,
        .. TransportDataErasure.Tables,
        .. AnalyticsDataErasure.Tables,
    ];
}

using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Persistence.Audit;

namespace PantryCooks.Household.Domain.Managers.DataRights;

/// <summary>
/// Every table in the <c>household</c> schema, with what an account's deletion does to it (RP.0.8, PC-53). A shared
/// household outlives any one of its members (PC-411). <c>AccountDataCoverageTests</c> fails on a table left off.
/// </summary>
public static class HouseholdAccountData
{
    private const string ExportPending =
        "The export's open question (PC-53): how a second service's part reaches Identity's archive is decided by "
        + "the prompt that joins the export. Deletion does not wait for it.";

    public static IReadOnlyList<AccountDataTable> Tables { get; } =
    [
        new("Households", AccountErasure.Delete,
            "The account's personal household, and any shared one it was the last person in. A shared household with "
            + "other people in it is theirs and stays, with the name it has.")
        {
            NotExportedBecause = ExportPending,
        },
        new("HouseholdMembers", AccountErasure.Delete,
            "The account's place in every household, with the name it was known by there. When it owned the household, "
            + "the longest-standing member becomes the owner.")
        {
            NotExportedBecause = ExportPending,
        },
        new("HouseholdInvitations", AccountErasure.Delete,
            "Every invitation the account made. One somebody else emailed to this person's address cannot be found by an "
            + "account id, and is deleted when it expires, a week after it was sent.")
        {
            NotExportedBecause = ExportPending,
        },
        new("InvitationsMade", AccountErasure.Delete,
            "That the account made an invitation, and when, which its daily allowance is counted from.")
        {
            NotExportedBecause = "Bookkeeping of the last day, deleted once it is no longer counted.",
        },
        new("HouseholdActivity", AccountErasure.Anonymize,
            "Who joined, left or was removed from a household, and who did it. The change stays, because it is the "
            + "household's own record, and loses whom it names.")
        {
            NotExportedBecause = ExportPending,
        },
        new("ShoppingLists", AccountErasure.NotAccountData,
            "A household's shopping list (SL-01, RP.5.2): its name and when it was made. It is the household's, names nobody, "
            + "and goes with the household."),
        new("ShoppingListLines", AccountErasure.Anonymize,
            "What is on a household's list and the recipe it came from. The line stays for the people still in the "
            + "household and loses who added it and who ticked it off.")
        {
            NotExportedBecause = ExportPending,
        },
        new("MealPlanSlots", AccountErasure.Anonymize,
            "What a household planned to eat, and when (MP-01, RP.5.8). The plan stays for the people still in the "
            + "household and loses who planned each meal.")
        {
            NotExportedBecause = ExportPending,
        },
        new("MealPlanMarkers", AccountErasure.Anonymize,
            "The meals a household said it was not cooking — eating out, or skipped (MP-13, RP.5.9). The mark stays "
            + "for the people still in the household and loses who made it.")
        {
            NotExportedBecause = ExportPending,
        },
        new("Stores", AccountErasure.NotAccountData,
            "A household's stores (SL-04, RP.5.4): a name its people chose and a version. The household's, names nobody, and "
            + "goes with the household."),
        new("StoreAisles", AccountErasure.NotAccountData,
            "The order a household's store walks its aisles in: a store, an aisle's key and a place. Nobody's."),
        new("CatalogIngredients", AccountErasure.NotAccountData,
            "Household's copy of Catalog's ingredients (RP.5.4): a key, a state, a version and an aisle. Platform reference "
            + "data, the same for everybody."),
        new("CatalogAisles", AccountErasure.NotAccountData,
            "Household's copy of Catalog's aisles: a key, a name and a place in the catalogue's order. Platform reference data."),
        new("HouseholdAccountErasures", AccountErasure.Retain,
            "The tombstone: the opaque account id and when it was erased, nothing personal. It is what stops a late "
            + "delivery, or a session that outlived its account, from giving the account a household again.")
        {
            NotExportedBecause = "Written as the account is erased; there is no account left to export it to.",
        },
        .. AdminAuditDataErasure.Tables,
        .. TransportDataErasure.Tables,
        .. AnalyticsDataErasure.Tables,
    ];
}

using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Persistence.Audit;

namespace PantryCooks.Commerce.Domain.Managers.DataRights;

/// <summary>
/// Every table in the <c>commerce</c> schema, with what an account's deletion does to it (RP.0.8). Commerce holds who
/// took each recorded action on an affiliate link and nothing else about anyone, which is why it joins the deletion
/// workflow in the change that creates it (PC-53). Its funnel rows (RP.0.11) name nobody, because Commerce has not
/// declared that it erases them (PC-82). <c>AccountDataCoverageTests</c> fails on a table left off.
/// </summary>
public static class CommerceAccountData
{
    public static IReadOnlyList<AccountDataTable> Tables { get; } =
    [
        new("AffiliateLinks", AccountErasure.NotAccountData,
            "The affiliate links for equipment and ingredients (GR-09, RP.4.6): a product, a shop, an address and what "
            + "it is for. A link is the site's and names no account; who added or changed one is the admin audit "
            + "log's."),
        new("CatalogSubjects", AccountErasure.NotAccountData,
            "Commerce's copy of Catalog's equipment terms and ingredients, which is platform reference data and "
            + "nobody's."),
        .. AdminAuditDataErasure.Tables,
        .. TransportDataErasure.Tables,
        .. AnalyticsDataErasure.Tables,
    ];
}

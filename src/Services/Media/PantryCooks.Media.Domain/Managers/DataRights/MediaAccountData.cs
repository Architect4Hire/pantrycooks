using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Persistence.Audit;

namespace PantryCooks.Media.Domain.Managers.DataRights;

/// <summary>
/// Every table in the <c>media</c> schema, with what an account's deletion does to it (RP.0.8, PC-53). Media is the
/// first service besides Identity to hold account data, so it is the first to answer
/// <c>Identity.AccountDeletionRequested</c>: it deletes the account's assets, the versions under them, the renditions
/// made from those, and the bytes of all three, then publishes <c>Media.AccountDataErased</c>.
/// </summary>
/// <remarks>
/// <para>
/// <c>AccountDataCoverageTests</c> fails on a table left off this list, on a table that holds account data and is
/// neither exported nor withheld with a reason, and on a column that is neither.
/// </para>
/// <para>
/// Nothing is exported yet, and that is PC-53's open question rather than a decision taken here: the archive Identity
/// builds is one service's today, and how a second service's part travels into it — a blob referenced by event, or a
/// synchronous read at download — is decided by the prompt that joins the export. Deletion does not wait for that
/// answer, because an account that asks to be forgotten is not owed an archive first.
/// </para>
/// </remarks>
public static class MediaAccountData
{
    private const string ExportPending =
        "The picture files themselves are the export's open question (PC-53): how a second service's part reaches "
        + "Identity's archive is decided by the prompt that joins the export. Deletion does not wait for it.";

    public static IReadOnlyList<AccountDataTable> Tables { get; } =
    [
        new("MediaAssets", AccountErasure.Delete, "Every asset the account uploaded, and its words about each.")
        {
            NotExportedBecause = ExportPending,
        },
        new("MediaAssetVersions", AccountErasure.Delete, "The uploaded originals of those assets, and their bytes in storage.")
        {
            NotExportedBecause = ExportPending,
        },
        new("MediaRenditions", AccountErasure.Delete, "The renditions made from those originals, and their bytes in storage.")
        {
            NotExportedBecause = ExportPending,
        },
        new("MediaAccountErasures", AccountErasure.Retain,
            "The tombstone: the opaque account id and when its pictures went, nothing personal and nothing about the "
            + "pictures. Kept because it is what refuses a write that was already in flight when the erasure ran, and "
            + "because it shows the erasure was done (PC-53).")
        {
            NotExportedBecause = "Written as the account's pictures are erased; there is no account left to export it to.",
        },
        .. AdminAuditDataErasure.Tables,
        .. TransportDataErasure.Tables,
        .. AnalyticsDataErasure.Tables,
    ];
}

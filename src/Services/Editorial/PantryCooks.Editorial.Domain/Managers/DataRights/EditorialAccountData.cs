using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Persistence.Audit;

namespace PantryCooks.Editorial.Domain.Managers.DataRights;

/// <summary>
/// Every table in the <c>editorial</c> schema, with what an account's deletion does to it (RP.0.8). Editorial holds
/// who wrote each piece, who tested each recipe and who took each recorded action; all three are cleared and every
/// row stays
/// (<c>AccountErasure.Anonymize</c>), which is why Editorial joins the deletion workflow in the change that creates
/// it (PC-53). Its funnel rows (RP.0.11) name nobody, because Editorial has not declared that it erases them
/// (<c>ErasesAnalyticsAccounts</c>, PC-82) and so records anonymous counts only.
/// <c>AccountDataCoverageTests</c> fails on a table left off, and on a column neither exported nor withheld with a
/// reason.
/// </summary>
public static class EditorialAccountData
{
    private const string ExportPending =
        "The export's open question (PC-53): how a second service's part reaches Identity's archive is decided by "
        + "the prompt that joins the export. Deletion does not wait for it.";

    public static IReadOnlyList<AccountDataTable> Tables { get; } =
    [
        new("EditorialItems", AccountErasure.Anonymize,
            "One piece of editorial content in the CMS workflow (AD-01, RP.4.1): its kind, its title and slug as the "
            + "desk wrote them, the standfirst, its state, when it was created, last changed, scheduled and first "
            + "published, the editor's last words about it, and the account that wrote it. The deletion clears the "
            + "writer and keeps the row: a published article is content the site keeps and it loses its byline, "
            + "exactly as a recipe does when its author leaves (PC-137), and a piece deleted out from under an "
            + "editor's review would be a URL that stopped working because somebody closed their account. The "
            + "editor's note goes with the writer, because it was written to them and there is nobody left to read "
            + "it — though the same words stay in the admin audit log, which is append-only and records what the "
            + "desk did rather than anything about the person it was said to.")
        {
            NotExportedBecause = ExportPending,
        },
        new("RecipeTests", AccountErasure.Anonymize,
            "The test kitchen's verdict on one recipe (ED-01, RP.4.2): the recipe it is about, its title and slug as "
            + "Recipes answered them, when the kitchen marked it tested, what the kitchen found in the tester's own "
            + "words, and the account that last recorded it. The deletion clears the tester and keeps the verdict: "
            + "what the kitchen found is a fact about the recipe, and whose hand wrote it is the person's (PC-137's "
            + "rule). A verdict deleted with its tester would take a badge off a published recipe because somebody "
            + "closed their account.")
        {
            NotExportedBecause = ExportPending,
        },
        .. AdminAuditDataErasure.Tables,
        .. TransportDataErasure.Tables,
        .. AnalyticsDataErasure.Tables,
    ];
}

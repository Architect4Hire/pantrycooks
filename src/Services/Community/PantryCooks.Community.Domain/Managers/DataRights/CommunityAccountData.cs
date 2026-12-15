using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Persistence.Audit;

namespace PantryCooks.Community.Domain.Managers.DataRights;

/// <summary>
/// Every table in the <c>community</c> schema, with what an account's deletion does to it (RP.0.8). Community holds
/// three things about a person: who submitted the item in the moderation queue, who decided about it, and who rated
/// a recipe (CM-03, RP.3.7). All three are cleared and the rows stay — a moderation decision is the record of what the platform did, and an audit of it
/// outlives the people in it (<c>AccountErasure.Anonymize</c>), which is why Community joins the deletion workflow in
/// the change that creates it (PC-53). Its funnel rows (RP.0.11) name nobody, because Community has not declared that
/// it erases them (<c>ErasesAnalyticsAccounts</c>, PC-82) and so records anonymous counts only.
/// <c>AccountDataCoverageTests</c> fails on a table left off, and on a column neither exported nor withheld with a
/// reason.
/// </summary>
public static class CommunityAccountData
{
    private const string ExportPending =
        "The export's open question (PC-53): how a second service's part reaches Identity's archive is decided by "
        + "the prompt that joins the export. Deletion does not wait for it.";

    public static IReadOnlyList<AccountDataTable> Tables { get; } =
    [
        new("ModerationItems", AccountErasure.Anonymize,
            "One thing waiting for a moderator, or judged (RP.3.2): its kind, the service and id of the thing judged, "
            + "the title as its author wrote it, when it was submitted and queued, the state, the decision in force "
            + "with the moderator's reason, and when. The deletion clears the author and the moderator and keeps the "
            + "row: a decision is the platform's record of what it did.")
        {
            NotExportedBecause = ExportPending,
        },
        new("ModerationDecisions", AccountErasure.Anonymize,
            "Every decision ever taken on one item: what was decided, why in the moderator's words, and when. The "
            + "deletion clears the moderator and keeps the row.")
        {
            NotExportedBecause = ExportPending,
        },
        new("ModerationScores", AccountErasure.NotAccountData,
            "What a model found in one queued item's title (AI-07, RP.3.4): a spam and a toxicity figure, the one "
            + "figure the queue may be ordered by, a sentence for the moderator, and the model and prompt version "
            + "the label's provenance line names. Nothing about a person: the note is a model's words about a title, "
            + "and the run that produced it was metered against a platform account rather than the author's, so an "
            + "account's deletion leaves it alone."),
        new("ModerationScoreFlags", AccountErasure.NotAccountData,
            "The reasons one score named, from the published closed list. Rows rather than a joined string so a "
            + "moderator can filter by one. Nothing about a person."),
        new("RecipeReviews", AccountErasure.Anonymize,
            "One account's rating of one recipe (CM-03, RP.3.7): the recipe, the stars, the words as their author "
            + "last wrote them, which reading of them is with the moderators and why, and the words the public "
            + "reads. The deletion clears the author and keeps the row: a published review is content with an "
            + "author, as a published recipe is (PC-137), and taking a rating out of a recipe's average because its "
            + "author left would move a figure nobody changed their mind about.")
        {
            NotExportedBecause = ExportPending,
        },
        new("RecipeRatingSummaries", AccountErasure.NotAccountData,
            "Each recipe's rating count, the sum of its stars and how many of its reviews are published (CM-03, "
            + "RP.3.7). A figure about a recipe and about nobody: an average is nobody's, and an account's deletion "
            + "leaves it alone because the rating it cleared stays in the count."),
        new("Recipes", AccountErasure.NotAccountData,
            "Community's copy of the published recipes: the id, the title, the slug and whether the recipe has left "
            + "the public, from Recipes' own events (CM-03, RP.3.7). Published content, and Recipes sends no author "
            + "(PC-181), so there is nothing of anyone's in it."),
        new("Backfills", AccountErasure.NotAccountData,
            "How far the fill of that copy has read. One row per fill; nothing about a person."),
        .. AdminAuditDataErasure.Tables,
        .. TransportDataErasure.Tables,
        .. AnalyticsDataErasure.Tables,
    ];
}

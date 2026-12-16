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
        new("RecipeMadeIts", AccountErasure.Anonymize,
            "One account's \"I made it\" check-in of one recipe on one day (CM-04, RP.3.8): the recipe, the day, the "
            + "note as its author last wrote it, which reading of the content is with the moderators and why, and "
            + "which reading the gallery shows. The deletion clears the author and keeps the row, as a review's is "
            + "kept (PC-137's rule), and takes an unpublished note with it (PC-334's rule): a note nobody passed is "
            + "one nobody may ever read.")
        {
            NotExportedBecause = ExportPending,
        },
        new("RecipeMadeItPhotos", AccountErasure.Delete,
            "Which of Media's pictures a check-in shows, in the author's own order, and which reading of the content "
            + "each was passed in (CM-04, RP.3.8). Deleted with the account, because Media deletes the bytes with it: "
            + "a check-in keeps its words and loses its pictures rather than pointing at nothing. A check-in left "
            + "with neither leaves the gallery.")
        {
            NotExportedBecause = ExportPending,
        },
        new("Pictures", AccountErasure.Delete,
            "Community's projection of Media's ready review photographs (CM-04, RP.3.8): the asset, the uploader, the "
            + "intrinsic size, the uploader's words about what is visible and the credit they asked for. Deleted with "
            + "the account, because the bytes are Media's and go with it (PC-101's rule) — without this a "
            + "photographer who deleted their account would still be credited in a live gallery.")
        {
            NotExportedBecause = ExportPending,
        },
        new("PictureRenditions", AccountErasure.Delete,
            "The widths and formats Media rendered of those pictures. Deleted with the picture they belong to, which "
            + "the database does.")
        {
            NotExportedBecause = ExportPending,
        },
        new("AccountErasures", AccountErasure.Retain,
            "The tombstone: the opaque account id and when its pictures went, nothing personal and nothing about the "
            + "pictures. Kept because it is what refuses a Media.MediaReady already in flight when the erasure ran, "
            + "and because it shows the erasure was done (PC-101's rule).")
        {
            NotExportedBecause =
                "Written as the account's pictures are erased; there is no account left to export it to.",
        },
        .. AdminAuditDataErasure.Tables,
        .. TransportDataErasure.Tables,
        .. AnalyticsDataErasure.Tables,
    ];
}

using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Persistence.Audit;

namespace PantryCooks.Community.Domain.Managers.DataRights;

/// <summary>
/// Every table in the <c>community</c> schema, with what an account's deletion does to it (RP.0.8). Community holds
/// who submitted the item in the moderation queue, who decided about it, who rated a recipe (CM-03, RP.3.7), who said
/// they made one (CM-04, RP.3.8), whose recipe its copy of the publications holds, and each cook's own public profile
/// (CM-08, RP.3.9). All but the profile are cleared and the rows stay — a moderation decision is the record of what the platform did, and an audit of it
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
        new("Recipes", AccountErasure.Anonymize,
            "Community's copy of the published recipes: the id, the title, the slug, whether the recipe has left the "
            + "public, and — since RP.3.9 — the account that wrote it, which is what lets a cook's profile list their "
            + "recipes without calling Recipes. The deletion clears the author and keeps the row: the recipe is "
            + "published content that outlives its author (PC-137), and Community must not forget that it is public. "
            + "Recipes writes no message when an author is erased, because nothing a visitor reads on the recipe "
            + "changes, so this copy clears the key itself.")
        {
            NotExportedBecause = ExportPending,
        },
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
        new("Profiles", AccountErasure.Delete,
            "One cook's public profile (CM-08, RP.3.9): the handle its page is read at, the name, the sentence and "
            + "the Media asset id of the picture, as its owner last wrote them and as a moderator passed them. "
            + "Deleted outright, unlike every other row here: a review and a check-in are content a recipe keeps and "
            + "they lose whom they name (PC-137's rule), but a profile *is* the person — a page with their name, "
            + "their face and their words on it, which nobody would be left to correct, answer for or take down. "
            + "Every byline of theirs goes with it, because a byline is read from this row and from nowhere else.")
        {
            NotExportedBecause = ExportPending,
        },
        new("ProfileEdits", AccountErasure.Delete,
            "That an account sent a reading of its profile to be judged (CM-08, RP.3.9): the account, the profile "
            + "and the instant, and nothing of the card itself. One append-only row per send, because a new reading "
            + "withdraws the one waiting (PC-335's rule) and an allowance counted from the queue would never bite — "
            + "which is what RecipeSubmissions is for in Recipes (PC-307). Deleted with the profile, as every record "
            + "of an account's having sent a recipe goes with the account (PC-308's rule).")
        {
            NotExportedBecause = ExportPending,
        },
        new("ContentReports", AccountErasure.Delete,
            "One member's report of one review, check-in or cook (CM-13, RP.3.10): what they reported, which of the "
            + "published categories they said was wrong with it, what they added in their own words, and when. One "
            + "row per reporter per thing, so pressing the button again replaces what was said rather than reporting "
            + "it twice. Deleted with the account, as every record of an account's having sent something is "
            + "(ProfileEdits, PC-308's rule): a report is an act of the member's, not content. What outlives it is "
            + "what moderation decided — the item's own decisions and the admin audit log — and the item's report "
            + "count, which is a figure about the thing and not about a person. Deleted a second way too: every "
            + "report *about* this cook goes with their profile, because those are strangers' words about a person "
            + "and the profile they name is deleted outright (PC-350). A report about a review or a check-in stays, "
            + "because the thing it is about stays.")
        {
            NotExportedBecause = ExportPending,
        },
        new("AccountBlocks", AccountErasure.Delete,
            "That one cook will not be shown another's content, and vice versa (CM-13, RP.3.10): the two accounts and "
            + "when. Deleted with the account on *either* side of it — a block is a setting of the blocker's, so it "
            + "goes with them as every other setting does, and a block against an account that no longer exists would "
            + "hide content that no longer has an author. Nothing of it is ever public: it is a filter the server "
            + "applies, and no read says that a reader cannot see something.")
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

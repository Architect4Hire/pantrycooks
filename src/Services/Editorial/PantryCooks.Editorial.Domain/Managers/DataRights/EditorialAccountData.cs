using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Persistence.Audit;

namespace PantryCooks.Editorial.Domain.Managers.DataRights;

/// <summary>
/// Every table in the <c>editorial</c> schema, with what an account's deletion does to it (RP.0.8). Editorial holds
/// who wrote each piece, who tested each recipe, whose byline each contributor page is and who took each recorded
/// action; all four are cleared and every row stays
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
        new("Contributors", AccountErasure.Anonymize,
            "What only a contributor has (ED-09, RP.4.3), hanging off the editorial item that is their page: where "
            + "they come from, their own site, and the PantryCooks account whose byline it is where there is one. "
            + "The deletion clears the account and keeps the page. This is the opposite of what a cook's public "
            + "profile does (PC-350) and for a stated reason: a cook's profile is the person's own page about "
            + "themselves, while this is the desk's published page about a contributor, which the desk wrote, "
            + "approved and published and therefore answers for — and a byline on a published article is part of the "
            + "content. The cost is real and is the owner's decision for RP.4.3: a departed writer's name and the "
            + "sentence under it stay on their masthead page until the desk archives it, and nothing about the page "
            + "says the account is gone. Most rows name no account at all: a PantryPress creator has none (ED-09).")
        {
            NotExportedBecause = ExportPending,
        },
        new("ItemBylines", AccountErasure.NotAccountData,
            "Whose names go under each piece's title, in the order a reader reads them (ED-09, RP.4.3): the piece, "
            + "the contributor's page and the position. It names no account — a byline points at a contributor's "
            + "page, not at an account — so an account's deletion does nothing to it, and the byline of a departed "
            + "writer changes only if the desk changes their page."),
        new("ArticleBlocks", AccountErasure.NotAccountData,
            "What an article is built from (ED-02, RP.4.4): its headings, its prose, its lists, its asides and the "
            + "recipes it embeds, each with where it comes in the article. It names no account — who wrote the "
            + "article is the piece's own `WriterAccountId`, and whose names go under it is its byline — so an "
            + "account's deletion does nothing to it. A recipe block holds a recipe's id and nothing else, which is "
            + "not account data either: a published recipe is public content. A product block holds the id of one of "
            + "Commerce's affiliate links (RP.4.6), which names nobody."),
        .. AdminAuditDataErasure.Tables,
        .. TransportDataErasure.Tables,
        .. AnalyticsDataErasure.Tables,
    ];
}

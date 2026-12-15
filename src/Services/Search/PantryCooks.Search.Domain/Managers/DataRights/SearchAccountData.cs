using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Persistence.Audit;

namespace PantryCooks.Search.Domain.Managers.DataRights;

/// <summary>
/// Every table in the <c>search</c> schema, with what an account's deletion does to it (RP.0.8). Search holds published
/// content and platform reference data and nothing about any account: Recipes sends no author (PC-181), so Search is not
/// a participant in an account's deletion (PC-53). The prompt that indexes a byline (RP.4.3) or a saved search (SR-06)
/// joins it, in that same change. <c>AccountDataCoverageTests</c> fails on a table left off, and on one listed here
/// that gains an account key.
/// </summary>
public static class SearchAccountData
{
    public static IReadOnlyList<AccountDataTable> Tables { get; } =
    [
        new("RecipeDocuments", AccountErasure.NotAccountData,
            "Published content: Search's copy of a published recipe as Recipes describes it, with no author (RP.1.13)."),
        new("RecipeDocumentTerms", AccountErasure.NotAccountData, "Which taxonomy terms a published recipe is described by."),
        new("Ingredients", AccountErasure.NotAccountData,
            "Platform reference data: Search's copy of Catalog's canonical ingredients and their words (RP.0.9)."),
        new("IngredientWords", AccountErasure.NotAccountData,
            "Platform reference data: each Catalog ingredient word a row, what a search's ingredients are looked up by (RP.1.15)."),
        new("TaxonomyTerms", AccountErasure.NotAccountData,
            "Platform reference data: Search's copy of Catalog's managed taxonomy terms (RP.1.6)."),
        new("RecipeViewCounts", AccountErasure.NotAccountData,
            "Published content: how often each of the week's most-viewed published recipes was looked at, as Recipes' own "
            + "funnel counted it and published it (RP.1.17, PC-202). A count of pages served, with no account, no "
            + "household and nothing about any person in it."),
        new("ViewRankingState", AccountErasure.NotAccountData,
            "Which snapshot of that leaderboard Search's copy was written from: a window and an instant (RP.1.17)."),
        new("TrendingRecipes", AccountErasure.NotAccountData,
            "Published content: the order the home page's trending row is drawn in, as Search's Worker last worked it "
            + "out from the leaderboard (RP.1.17, PC-203)."),
        new("RemovedRecipes", AccountErasure.NotAccountData,
            "Which recipes have left the public and at which revision (RP.3.2), so a publication delivered after the "
            + "hiding cannot put one back in the index. A recipe id and an instant; nobody's own."),
        new("RecipeRatings", AccountErasure.NotAccountData,
            "Each recipe's average rating, how many accounts have rated it and how many of those wrote words a "
            + "moderator published, as Community says them (CM-03, RP.3.7). A figure about a recipe and about "
            + "nobody: Community sends no author with it, an average is nobody's, and an account's deletion leaves "
            + "it alone because the rating it cleared stays in Community's own count."),
        new("BackfillProgress", AccountErasure.NotAccountData,
            "How far Search's fill of its copy from Recipes has read (PC-179), and the index's rebuild for a new document shape (RP.1.15)."),
        .. AdminAuditDataErasure.Tables,
        .. TransportDataErasure.Tables,
        .. AnalyticsDataErasure.Tables,
    ];
}

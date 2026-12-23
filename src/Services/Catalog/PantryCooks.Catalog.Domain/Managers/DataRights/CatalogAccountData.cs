using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Persistence.Audit;

namespace PantryCooks.Catalog.Domain.Managers.DataRights;

/// <summary>
/// Every table in the <c>catalog</c> schema, with what an account's deletion does to it (RP.0.8). The catalogue
/// itself is platform reference data and holds nothing about any account; what Catalog holds about a person is the
/// admin audit log's actor — who changed an ingredient (RP.3.1, AD-09, the record PC-62 left to that prompt) — which
/// is why Catalog joined the deletion workflow in that change (PC-53). Its funnel rows (RP.0.11) still name nobody,
/// because Catalog has not declared that it erases them (<c>ErasesAnalyticsAccounts</c>, PC-82) and so records
/// anonymous counts only; the day it declares that, in that same change, its rows may name a consenting account.
/// <c>AccountDataCoverageTests</c> fails on a table left off, and on one listed here that gains an account key.
/// </summary>
/// <remarks>
/// Who changed an ingredient is not on the ingredient: it is one row of the admin audit log, which every service's
/// context maps and whose erasure clears the actor and keeps the action
/// (<c>AdminAuditDataErasure</c>, rp-0-9-ingredient-catalogue.md, PC-62).
/// </remarks>
public static class CatalogAccountData
{
    private const string Reference = "Platform reference data: the canonical ingredient catalogue (RP.0.9).";
    private const string Vocabulary = "A reference vocabulary the catalogue's foreign keys point at.";

    public static IReadOnlyList<AccountDataTable> Tables { get; } =
    [
        new("Ingredients", AccountErasure.NotAccountData, Reference),
        new("IngredientNames", AccountErasure.NotAccountData, Reference),
        new("IngredientSynonyms", AccountErasure.NotAccountData, Reference),
        new("IngredientLookupKeys", AccountErasure.NotAccountData, Reference),
        new("IngredientAllergens", AccountErasure.NotAccountData, Reference),
        new("IngredientDiets", AccountErasure.NotAccountData, Reference),
        new("IngredientDensities", AccountErasure.NotAccountData, Reference),
        new("IngredientNutritionReferences", AccountErasure.NotAccountData, Reference),
        new("StarterImports", AccountErasure.NotAccountData,
            "Which version of the starter catalogue and the starter taxonomy was loaded, and when."),
        new("TaxonomyTerms", AccountErasure.NotAccountData,
            "Platform reference data: the managed terms a recipe is described by (RP.1.6), which the editors' "
            + "taxonomy manager creates, renames, merges and retires (AD-04, RP.4.5). Who changed one is the admin "
            + "audit log's, as who changed an ingredient is."),
        new("TaxonomyTermNames", AccountErasure.NotAccountData,
            "A taxonomy term's words in one locale: its name, and the landing copy of the page that browses it "
            + "(RP.4.5). Editorial words about a category, never about anybody."),
        new("Aisles", AccountErasure.NotAccountData, Vocabulary),
        new("Allergens", AccountErasure.NotAccountData, Vocabulary),
        new("Diets", AccountErasure.NotAccountData, Vocabulary),
        new("NutritionSources", AccountErasure.NotAccountData, Vocabulary),
        new("MeasurementUnits", AccountErasure.NotAccountData, Vocabulary),
        .. AdminAuditDataErasure.Tables,
        .. TransportDataErasure.Tables,
        .. AnalyticsDataErasure.Tables,
    ];
}

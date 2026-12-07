using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Analytics;

namespace PantryCooks.Catalog.Domain.Managers.DataRights;

/// <summary>
/// Every table in the <c>catalog</c> schema, with what an account's deletion does to it (RP.0.8). Catalog is
/// platform reference data and holds nothing about any account: its funnel rows (RP.0.11) name nobody, because
/// Catalog has not declared that it erases them (<c>ErasesAnalyticsAccounts</c>, PC-82) and so records anonymous
/// counts only. The day it joins the deletion workflow (PC-53) and declares the erasure, its rows may name a
/// consenting account — in that same change. <c>AccountDataCoverageTests</c> fails on a table left off, and on one
/// listed here that gains an account key.
/// </summary>
/// <remarks>
/// Who changed an ingredient is not recorded here: that is the admin audit log's (RP.3.1, AD-09), which would make it
/// account data this list then has to account for (rp-0-9-ingredient-catalogue.md, PC-62).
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
            "Platform reference data: the managed terms a recipe is described by (RP.1.6). Who changed one is the "
            + "admin audit log's (RP.3.1), as for an ingredient (PC-62)."),
        new("TaxonomyTermNames", AccountErasure.NotAccountData, "A taxonomy term's words in one locale."),
        new("Aisles", AccountErasure.NotAccountData, Vocabulary),
        new("Allergens", AccountErasure.NotAccountData, Vocabulary),
        new("Diets", AccountErasure.NotAccountData, Vocabulary),
        new("NutritionSources", AccountErasure.NotAccountData, Vocabulary),
        new("MeasurementUnits", AccountErasure.NotAccountData, Vocabulary),
        .. TransportDataErasure.Tables,
        .. AnalyticsDataErasure.Tables,
    ];
}

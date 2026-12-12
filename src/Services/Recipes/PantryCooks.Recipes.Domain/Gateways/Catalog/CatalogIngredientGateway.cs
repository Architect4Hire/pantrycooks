using PantryCooks.Catalog.Contracts;
using PantryCooks.Recipes.Domain.Managers.Ingredients;

namespace PantryCooks.Recipes.Domain.Gateways.Catalog;

/// <summary>
/// Catalog, as Recipes reads its canonical ingredients: every one, a page at a time, for the projection's backfill
/// when the service starts (RP.1.8, PC-141). Another PantryCooks service is an external system, so this is a Gateway
/// (<c>.claude/rules/backend.md</c>, "Repository and Gateway").
/// </summary>
internal interface ICatalogIngredientGateway
{
    /// <summary>One page of every ingredient Catalog holds, mapped to the projection's own shape.</summary>
    /// <exception cref="HttpRequestException">Catalog could not be reached, or refused.</exception>
    Task<(IReadOnlyList<IngredientUpdate> Ingredients, string? NextAfter)> ListPageAsync(
        string? afterKey, CancellationToken cancellationToken);
}

/// <summary>Over Catalog's typed internal client. Catalog's types stop here.</summary>
internal sealed class CatalogIngredientGateway(CatalogInternalClient catalog) : ICatalogIngredientGateway
{
    public async Task<(IReadOnlyList<IngredientUpdate> Ingredients, string? NextAfter)> ListPageAsync(
        string? afterKey, CancellationToken cancellationToken)
    {
        var page = await catalog.GetIngredientsAsync(afterKey, cancellationToken).ConfigureAwait(false);

        return ([.. (page.Ingredients ?? []).Select(IngredientUpdates.From)], page.NextAfter);
    }
}

/// <summary>Catalog's ingredient, in either of its two shapes, as the projection's update.</summary>
internal static class IngredientUpdates
{
    public static IngredientUpdate From(IngredientV1 ingredient) => new(
        ingredient.IngredientId,
        ingredient.Key,
        ingredient.State,
        ingredient.MergedIntoId,
        ingredient.Version,
        [.. (ingredient.Names ?? []).Select(name => new IngredientNameUpdate(name?.Locale ?? string.Empty, name?.Singular ?? string.Empty, name?.Plural))],
        [.. (ingredient.Words ?? []).Select(word => new IngredientWordUpdate(word?.Locale ?? string.Empty, word?.Form ?? string.Empty, word?.Kind ?? string.Empty))],
        ingredient.Allergens is null ? null : [.. ingredient.Allergens.Select(flag => (flag?.Allergen ?? string.Empty, flag?.Status ?? string.Empty))],
        ingredient.Diets is null ? null : [.. ingredient.Diets.Select(answer => (answer?.Diet ?? string.Empty, answer?.Status ?? string.Empty))],
        ingredient.Measures is not { } measures
            ? null
            : new IngredientMeasuresUpdate(measures.Density?.Grams, measures.Density?.Amount, measures.Density?.Unit, measures.Measure));

    public static IngredientUpdate From(IngredientChangedV1 ingredient) => From(new IngredientV1(
        ingredient.IngredientId,
        ingredient.Key,
        ingredient.State,
        ingredient.MergedIntoId,
        ingredient.Version,
        ingredient.Names,
        ingredient.Words,
        ingredient.Allergens,
        ingredient.Diets,
        ingredient.Measures));
}

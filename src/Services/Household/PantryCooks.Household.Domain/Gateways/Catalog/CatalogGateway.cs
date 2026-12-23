using PantryCooks.Catalog.Contracts;
using PantryCooks.Household.Domain.Managers.Catalog;

namespace PantryCooks.Household.Domain.Gateways.Catalog;

/// <summary>
/// Catalog's ingredients and aisles, read for Household's copy when the service starts (SL-04, RP.5.4): one synchronous
/// read, made by the service for itself and never inside a request. Catalog's types stop here.
/// </summary>
internal interface ICatalogGateway
{
    Task<(IReadOnlyList<CatalogIngredientUpdate> Ingredients, string? Next)> IngredientsAsync(string? after, CancellationToken cancellationToken);

    Task<IReadOnlyList<CatalogAisleUpdate>> AislesAsync(CancellationToken cancellationToken);
}

internal sealed class CatalogGateway(CatalogInternalClient catalog) : ICatalogGateway
{
    public async Task<(IReadOnlyList<CatalogIngredientUpdate> Ingredients, string? Next)> IngredientsAsync(
        string? after, CancellationToken cancellationToken)
    {
        var page = await catalog.GetIngredientsAsync(after, cancellationToken).ConfigureAwait(false);
        return ([.. page.Ingredients.Select(Map)], page.NextAfter);
    }

    public async Task<IReadOnlyList<CatalogAisleUpdate>> AislesAsync(CancellationToken cancellationToken) =>
        [.. (await catalog.GetAislesAsync(cancellationToken).ConfigureAwait(false)).Aisles
            .Select(aisle => new CatalogAisleUpdate(aisle.Key, aisle.Name, aisle.Position))];

    internal static CatalogIngredientUpdate Map(IngredientV1 ingredient) =>
        new(ingredient.IngredientId, ingredient.Key, ingredient.State, ingredient.MergedIntoId, ingredient.Version, ingredient.Aisle,
            NameOf(ingredient.Names));

    internal static CatalogIngredientUpdate Map(IngredientChangedV1 ingredient) =>
        new(ingredient.IngredientId, ingredient.Key, ingredient.State, ingredient.MergedIntoId, ingredient.Version, ingredient.Aisle,
            NameOf(ingredient.Names));

    /// <summary>Its singular name in the default locale (RP.5.6); null when Catalog gave none, as for a merged one's history.</summary>
    private static string? NameOf(IReadOnlyList<IngredientNameV1>? names) =>
        (names ?? []).FirstOrDefault(name => string.Equals(name?.Locale, CatalogCopyLimits.Locale, StringComparison.OrdinalIgnoreCase))
            ?.Singular is { } singular && !string.IsNullOrWhiteSpace(singular)
            ? singular.Trim()
            : null;
}

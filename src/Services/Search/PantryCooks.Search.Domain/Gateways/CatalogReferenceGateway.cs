using PantryCooks.Catalog.Contracts;
using PantryCooks.Search.Domain.Managers.Projection;

namespace PantryCooks.Search.Domain.Gateways;

/// <summary>
/// Catalog's internal reads of every canonical ingredient and every taxonomy term, through Catalog's own typed client:
/// what Search's copies are filled from when it starts, as Recipes' are (PC-130, PC-141).
/// </summary>
internal interface ICatalogReferenceGateway
{
    Task<(IReadOnlyList<IngredientUpdate> Ingredients, string? NextAfter)> ListIngredientsAsync(
        string? afterKey, CancellationToken cancellationToken);

    Task<IReadOnlyList<TermUpdate>> ListTermsAsync(CancellationToken cancellationToken);
}

internal sealed class CatalogReferenceGateway(CatalogInternalClient catalog) : ICatalogReferenceGateway
{
    public async Task<(IReadOnlyList<IngredientUpdate> Ingredients, string? NextAfter)> ListIngredientsAsync(
        string? afterKey, CancellationToken cancellationToken)
    {
        var page = await catalog.GetIngredientsAsync(afterKey, cancellationToken).ConfigureAwait(false);
        return ([.. (page.Ingredients ?? []).Where(ingredient => ingredient is not null).Select(ingredient =>
            IngredientUpdate.From(
                ingredient.IngredientId, ingredient.Key, ingredient.State, ingredient.MergedIntoId, ingredient.Version, ingredient.Words))],
            page.NextAfter);
    }

    public async Task<IReadOnlyList<TermUpdate>> ListTermsAsync(CancellationToken cancellationToken)
    {
        var terms = await catalog.GetTaxonomyTermsAsync(cancellationToken).ConfigureAwait(false);
        return [.. (terms.Terms ?? []).Where(term => term is not null).Select(term =>
            TermUpdate.From(term.TermId, term.Facet, term.Key, term.State, term.Version, term.Names, term.MergedIntoId, term.Landing))];
    }
}

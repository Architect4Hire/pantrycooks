using PantryCooks.Catalog.Contracts;
using PantryCooks.Commerce.Domain.Managers.CatalogSubjects;

namespace PantryCooks.Commerce.Domain.Gateways.Catalog;

/// <summary>
/// Catalog's internal reads, through Catalog's own typed client: what the projection is filled from when the service
/// starts, as Recipes' and Search's are (PC-130, PC-141). Never called inside a request.
/// </summary>
internal interface ICatalogSubjectGateway
{
    /// <summary>Every equipment term, in every state.</summary>
    Task<IReadOnlyList<SubjectUpdate>> ListEquipmentAsync(CancellationToken cancellationToken);

    /// <summary>One page of every ingredient, in key order, and the key to ask after for the next.</summary>
    Task<(IReadOnlyList<SubjectUpdate> Subjects, string? Next)> ListIngredientsAsync(
        string? after, CancellationToken cancellationToken);
}

internal sealed class CatalogSubjectGateway(CatalogInternalClient catalog) : ICatalogSubjectGateway
{
    public async Task<IReadOnlyList<SubjectUpdate>> ListEquipmentAsync(CancellationToken cancellationToken)
    {
        var terms = await catalog.GetTaxonomyTermsAsync(cancellationToken).ConfigureAwait(false);

        return
        [
            .. (terms.Terms ?? [])
                .Where(term => term is not null)
                .Select(term => SubjectUpdate.FromTerm(
                    term.TermId, term.Facet, term.Key, term.State, term.Version, term.Names, term.MergedIntoId))
                .OfType<SubjectUpdate>(),
        ];
    }

    public async Task<(IReadOnlyList<SubjectUpdate> Subjects, string? Next)> ListIngredientsAsync(
        string? after, CancellationToken cancellationToken)
    {
        var page = await catalog.GetIngredientsAsync(after, cancellationToken).ConfigureAwait(false);
        List<SubjectUpdate> subjects =
        [
            .. (page.Ingredients ?? [])
                .Where(ingredient => ingredient is not null)
                .Select(ingredient => SubjectUpdate.FromIngredient(
                    ingredient.IngredientId, ingredient.Key, ingredient.State, ingredient.MergedIntoId, ingredient.Version, ingredient.Names)),
        ];

        return (subjects, page.NextAfter);
    }
}

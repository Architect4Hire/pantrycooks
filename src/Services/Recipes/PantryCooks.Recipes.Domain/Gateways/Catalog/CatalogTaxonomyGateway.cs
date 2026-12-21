using PantryCooks.Catalog.Contracts;
using PantryCooks.Recipes.Domain.Managers.Taxonomy;

namespace PantryCooks.Recipes.Domain.Gateways.Catalog;

/// <summary>
/// Catalog, as Recipes reads it: every managed taxonomy term, for the projection's backfill when the service starts
/// (RP.1.6, PC-130). Another PantryCooks service is an external system, so this is a Gateway and nothing else calls
/// Catalog (<c>.claude/rules/backend.md</c>, "Repository and Gateway").
/// </summary>
internal interface ICatalogTaxonomyGateway
{
    /// <summary>Every term Catalog holds, in every state, mapped to the projection's own shape.</summary>
    /// <exception cref="HttpRequestException">Catalog could not be reached, or refused.</exception>
    Task<IReadOnlyList<TermUpdate>> ListTermsAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Over Catalog's typed internal client, which carries the service token, the service discovery and the ceiling on
/// the whole call (<c>AddInternalServiceClient</c>). Catalog's types stop here.
/// </summary>
internal sealed class CatalogTaxonomyGateway(CatalogInternalClient catalog) : ICatalogTaxonomyGateway
{
    public async Task<IReadOnlyList<TermUpdate>> ListTermsAsync(CancellationToken cancellationToken)
    {
        var answer = await catalog.GetTaxonomyTermsAsync(cancellationToken).ConfigureAwait(false);

        return [.. (answer.Terms ?? []).Select(term => new TermUpdate(
            term.TermId,
            term.Facet,
            term.Key,
            term.State,
            term.Version,
            [.. (term.Names ?? []).Select(name => new TermNameUpdate(name.Locale, name.Name))],
            TermUpdate.SurvivorOf(term.State, term.MergedIntoId)))];
    }
}

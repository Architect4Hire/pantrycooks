using PantryCooks.BuildingBlocks.Analytics;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Catalog.Domain.Business;
using PantryCooks.Catalog.Domain.Data;
using PantryCooks.Catalog.Domain.Managers.Analytics;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Domain.Managers.Starter;
using PantryCooks.Catalog.Domain.Managers.Taxonomy;

namespace PantryCooks.Catalog.Domain.Facade;

/// <summary>
/// The catalogue's public reads (<c>/api/v1/catalog</c>): anyone may ask, signed in or not, since nothing here is
/// anyone's own. Reused by the internal reads and the AI plugins that later prompts add.
/// </summary>
public interface ICatalogFacade
{
    Task<OperationResult<IngredientLookupServiceModel>> LookupAsync(string? query, string? locale, CancellationToken cancellationToken);

    Task<OperationResult<IngredientSuggestionsServiceModel>> SuggestAsync(string? query, string? locale, int? limit, CancellationToken cancellationToken);

    Task<OperationResult<IngredientServiceModel>> GetIngredientAsync(string key, string? locale, CancellationToken cancellationToken);

    /// <summary>
    /// One page of every ingredient in every state, after <paramref name="afterKey"/> in key order: the internal read
    /// another service's projection is filled from (RP.1.8, PC-141).
    /// </summary>
    Task<IngredientsPageV1> IngredientsForServicesAsync(string? afterKey, CancellationToken cancellationToken);

    /// <summary>Every aisle, in the catalogue's order, for another service's projection (RP.5.4).</summary>
    AislesV1 AislesForServices();

    OperationResult<CatalogReferenceServiceModel> Reference(string? locale);
}

/// <summary>
/// The editors' boundary (<c>/api/v1/admin/catalog/ingredients</c>). The route policy admits the <c>Editor</c> platform
/// role only (rp-0-9-ingredient-catalogue.md, PC-58); nothing here takes an account from the request.
/// </summary>
public interface IIngredientAdminFacade
{
    Task<OperationResult<AdminIngredientPageServiceModel>> ListAsync(
        string? query, string? status, string? cursor, int? limit, CancellationToken cancellationToken);

    Task<OperationResult<AdminIngredientServiceModel>> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<OperationResult<AdminIngredientServiceModel>> CreateAsync(CreateIngredientViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AdminIngredientServiceModel>> SaveAsync(Guid id, SaveIngredientViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AdminIngredientServiceModel>> RetireAsync(Guid id, IngredientStateViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AdminIngredientServiceModel>> ReinstateAsync(Guid id, IngredientStateViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AdminIngredientServiceModel>> MergeAsync(Guid id, MergeIngredientViewModel input, CancellationToken cancellationToken);
}

/// <summary>
/// The managed taxonomy (RP.1.6, RC-06): the public read an editor picks a recipe's terms from, and the internal read
/// another service's projection is filled from. Nothing here is anyone's own.
/// </summary>
public interface ITaxonomyFacade
{
    /// <summary>The active terms of <paramref name="facet"/>, or of every facet when it is null, by name.</summary>
    Task<OperationResult<TaxonomyServiceModel>> OfferedAsync(string? facet, string? locale, CancellationToken cancellationToken);

    /// <summary>
    /// Every term in every state, for a service filling its projection when it starts (PC-60's backfill). Behind the
    /// internal route, which takes service tokens only.
    /// </summary>
    Task<TaxonomyTermsV1> AllForServicesAsync(CancellationToken cancellationToken);
}

/// <summary>
/// The taxonomy editors' boundary (<c>/api/v1/admin/catalog/taxonomy</c>, AD-04, RP.4.5): create, rename, write a hub's
/// copy, retire, reinstate and merge. The route policy admits the <c>Editor</c> platform role only, as the
/// ingredients' does (PC-58); nothing here takes an account from the request.
/// </summary>
public interface ITaxonomyAdminFacade
{
    Task<OperationResult<AdminTaxonomyTermPageServiceModel>> ListAsync(
        string? facet, string? state, string? query, string? cursor, int? limit, CancellationToken cancellationToken);

    Task<OperationResult<AdminTaxonomyTermServiceModel>> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<OperationResult<AdminTaxonomyTermServiceModel>> CreateAsync(CreateTaxonomyTermViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AdminTaxonomyTermServiceModel>> SaveAsync(Guid id, SaveTaxonomyTermViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AdminTaxonomyTermServiceModel>> RetireAsync(Guid id, TaxonomyTermStateViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AdminTaxonomyTermServiceModel>> ReinstateAsync(Guid id, TaxonomyTermStateViewModel input, CancellationToken cancellationToken);

    /// <summary>Merges the term into another of its facet, for good; answers the one that is left.</summary>
    Task<OperationResult<AdminTaxonomyTermServiceModel>> MergeAsync(Guid id, MergeTaxonomyTermViewModel input, CancellationToken cancellationToken);
}

/// <summary>Loads the embedded starter catalogue and starter taxonomy, each once per version. Called by the Api's startup job.</summary>
public interface IStarterCatalogueFacade
{
    /// <summary>True when this call loaded it; false when it was already loaded.</summary>
    Task<bool> ImportEmbeddedAsync(CancellationToken cancellationToken);

    /// <summary>The starter taxonomy (RP.1.6): true when this call loaded it; false when it was already loaded.</summary>
    Task<bool> ImportStarterTaxonomyAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The starter hubs' landing copy (RP.4.5), after the starter taxonomy: true when this call loaded it; false when
    /// it was already loaded.
    /// </summary>
    Task<bool> ImportStarterHubCopyAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The starter diet review (RP.1.9), after the starter catalogue: true when this call loaded it; false when it was
    /// already loaded.
    /// </summary>
    Task<bool> ImportStarterDietsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The starter measure review (RP.2.2), after the starter catalogue: true when this call loaded it; false when it
    /// was already loaded.
    /// </summary>
    Task<bool> ImportStarterMeasuresAsync(CancellationToken cancellationToken);
}

internal sealed class CatalogFacade(ICatalogLookupBusiness business, IAnalyticsLog analytics) : ICatalogFacade
{
    public async Task<OperationResult<IngredientLookupServiceModel>> LookupAsync(
        string? query, string? locale, CancellationToken cancellationToken)
    {
        var result = await business.LookupAsync(query, locale, cancellationToken).ConfigureAwait(false);

        // An answered lookup is a search in the funnel (RP.0.11): how many words were asked about and whether the
        // catalogue knew them — never the words, and never the asker unless that account consented.
        if (result.Succeeded)
        {
            analytics.Record(AnalyticsEventNames.SearchPerformed, fields => fields
                .Choice("surface", CatalogFunnel.Surface)
                .Count("termCount", CatalogFunnel.TermsIn(query))
                .Count("resultCount", result.Value.Match is null ? 0 : 1));
        }

        return result;
    }

    public Task<OperationResult<IngredientSuggestionsServiceModel>> SuggestAsync(
        string? query, string? locale, int? limit, CancellationToken cancellationToken) =>
        business.SuggestAsync(query, locale, limit, cancellationToken);

    public Task<OperationResult<IngredientServiceModel>> GetIngredientAsync(string key, string? locale, CancellationToken cancellationToken) =>
        business.GetAsync(key, locale, cancellationToken);

    public OperationResult<CatalogReferenceServiceModel> Reference(string? locale) => business.Reference(locale);

    public Task<IngredientsPageV1> IngredientsForServicesAsync(string? afterKey, CancellationToken cancellationToken) =>
        business.PageForServicesAsync(afterKey, cancellationToken);

    public AislesV1 AislesForServices() => business.AislesForServices();
}

internal sealed class IngredientAdminFacade(IIngredientAdminBusiness business) : IIngredientAdminFacade
{
    public Task<OperationResult<AdminIngredientPageServiceModel>> ListAsync(
        string? query, string? status, string? cursor, int? limit, CancellationToken cancellationToken) =>
        business.ListAsync(query, status, cursor, limit, cancellationToken);

    public Task<OperationResult<AdminIngredientServiceModel>> GetAsync(Guid id, CancellationToken cancellationToken) =>
        business.GetAsync(id, cancellationToken);

    public Task<OperationResult<AdminIngredientServiceModel>> CreateAsync(CreateIngredientViewModel input, CancellationToken cancellationToken) =>
        business.CreateAsync(input, cancellationToken);

    public Task<OperationResult<AdminIngredientServiceModel>> SaveAsync(Guid id, SaveIngredientViewModel input, CancellationToken cancellationToken) =>
        business.SaveAsync(id, input, cancellationToken);

    public Task<OperationResult<AdminIngredientServiceModel>> RetireAsync(Guid id, IngredientStateViewModel input, CancellationToken cancellationToken) =>
        business.SetStatusAsync(id, input, IngredientStatuses.Retired, cancellationToken);

    public Task<OperationResult<AdminIngredientServiceModel>> ReinstateAsync(Guid id, IngredientStateViewModel input, CancellationToken cancellationToken) =>
        business.SetStatusAsync(id, input, IngredientStatuses.Active, cancellationToken);

    public Task<OperationResult<AdminIngredientServiceModel>> MergeAsync(Guid id, MergeIngredientViewModel input, CancellationToken cancellationToken) =>
        business.MergeAsync(id, input, cancellationToken);
}

internal sealed class TaxonomyFacade(ITaxonomyBusiness business) : ITaxonomyFacade
{
    public Task<OperationResult<TaxonomyServiceModel>> OfferedAsync(string? facet, string? locale, CancellationToken cancellationToken) =>
        business.OfferedAsync(facet, locale, cancellationToken);

    public Task<TaxonomyTermsV1> AllForServicesAsync(CancellationToken cancellationToken) => business.AllAsync(cancellationToken);
}

internal sealed class TaxonomyAdminFacade(ITaxonomyAdminBusiness business) : ITaxonomyAdminFacade
{
    public Task<OperationResult<AdminTaxonomyTermPageServiceModel>> ListAsync(
        string? facet, string? state, string? query, string? cursor, int? limit, CancellationToken cancellationToken) =>
        business.ListAsync(facet, state, query, cursor, limit, cancellationToken);

    public Task<OperationResult<AdminTaxonomyTermServiceModel>> GetAsync(Guid id, CancellationToken cancellationToken) =>
        business.GetAsync(id, cancellationToken);

    public Task<OperationResult<AdminTaxonomyTermServiceModel>> CreateAsync(CreateTaxonomyTermViewModel input, CancellationToken cancellationToken) =>
        business.CreateAsync(input, cancellationToken);

    public Task<OperationResult<AdminTaxonomyTermServiceModel>> SaveAsync(Guid id, SaveTaxonomyTermViewModel input, CancellationToken cancellationToken) =>
        business.SaveAsync(id, input, cancellationToken);

    public Task<OperationResult<AdminTaxonomyTermServiceModel>> RetireAsync(Guid id, TaxonomyTermStateViewModel input, CancellationToken cancellationToken) =>
        business.SetStateAsync(id, input, TaxonomyTermStates.Retired, cancellationToken);

    public Task<OperationResult<AdminTaxonomyTermServiceModel>> ReinstateAsync(Guid id, TaxonomyTermStateViewModel input, CancellationToken cancellationToken) =>
        business.SetStateAsync(id, input, TaxonomyTermStates.Active, cancellationToken);

    public Task<OperationResult<AdminTaxonomyTermServiceModel>> MergeAsync(Guid id, MergeTaxonomyTermViewModel input, CancellationToken cancellationToken) =>
        business.MergeAsync(id, input, cancellationToken);
}

internal sealed class StarterCatalogueFacade(IStarterCatalogueBusiness business, ITaxonomyBusiness taxonomy) : IStarterCatalogueFacade
{
    public async Task<bool> ImportEmbeddedAsync(CancellationToken cancellationToken) =>
        !(await business.ImportAsync(StarterCatalogue.Load(), cancellationToken).ConfigureAwait(false)).AlreadyApplied;

    public async Task<bool> ImportStarterDietsAsync(CancellationToken cancellationToken) =>
        !(await business.ImportDietsAsync(StarterDiets.Load(), cancellationToken).ConfigureAwait(false)).AlreadyApplied;

    public async Task<bool> ImportStarterMeasuresAsync(CancellationToken cancellationToken) =>
        !(await business.ImportMeasuresAsync(StarterMeasures.Load(), cancellationToken).ConfigureAwait(false)).AlreadyApplied;

    public async Task<bool> ImportStarterTaxonomyAsync(CancellationToken cancellationToken) =>
        !(await taxonomy.ImportStarterAsync(StarterTaxonomy.Version, StarterTaxonomy.Terms, cancellationToken).ConfigureAwait(false)).AlreadyApplied;

    public async Task<bool> ImportStarterHubCopyAsync(CancellationToken cancellationToken) =>
        !(await taxonomy.ImportStarterLandingAsync(StarterHubCopy.Version, StarterHubCopy.Entries, cancellationToken).ConfigureAwait(false)).AlreadyApplied;
}

/// <summary>
/// Catalog's part of an account's deletion (PC-53), which it joined in RP.3.1: the actor of every admin action it
/// recorded. Called by its <c>AccountDeletionRequested</c> consumer and by nothing else.
/// </summary>
public interface ICatalogErasureFacade
{
    /// <summary>
    /// Clears the account from every action it took and publishes Catalog's answer. Idempotent: an account with
    /// nothing left still answers, because the inbox is what makes a delivery happen once and Identity is still owed
    /// the reply.
    /// </summary>
    /// <returns>How many recorded actions lost their actor.</returns>
    Task<int> EraseAccountAsync(string accountId, CancellationToken cancellationToken);
}

internal sealed class CatalogErasureFacade(ICatalogErasureDataLayer catalog) : ICatalogErasureFacade
{
    public Task<int> EraseAccountAsync(string accountId, CancellationToken cancellationToken) =>
        Guid.TryParse(accountId, out var account)
            ? catalog.EraseAccountAsync(account, cancellationToken)

            // An account id the producer's outbox wrote is still checked to be one (.claude/rules/messaging.md).
            : throw new ArgumentException("Not an account id.", nameof(accountId));
}

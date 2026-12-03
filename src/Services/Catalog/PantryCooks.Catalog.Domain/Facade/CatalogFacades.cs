using PantryCooks.BuildingBlocks.Analytics;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Catalog.Domain.Business;
using PantryCooks.Catalog.Domain.Managers.Analytics;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Domain.Managers.Starter;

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

/// <summary>Loads the embedded starter catalogue, once per version. Called by the Api's startup job.</summary>
public interface IStarterCatalogueFacade
{
    /// <summary>True when this call loaded it; false when it was already loaded.</summary>
    Task<bool> ImportEmbeddedAsync(CancellationToken cancellationToken);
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

internal sealed class StarterCatalogueFacade(IStarterCatalogueBusiness business) : IStarterCatalogueFacade
{
    public async Task<bool> ImportEmbeddedAsync(CancellationToken cancellationToken) =>
        !(await business.ImportAsync(StarterCatalogue.Load(), cancellationToken).ConfigureAwait(false)).AlreadyApplied;
}

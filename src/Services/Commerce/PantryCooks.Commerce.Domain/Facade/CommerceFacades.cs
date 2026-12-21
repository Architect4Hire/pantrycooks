using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Commerce.Domain.Business;
using PantryCooks.Commerce.Domain.Managers.Affiliates;
using PantryCooks.Commerce.Domain.Managers.CatalogSubjects;

namespace PantryCooks.Commerce.Domain.Facade;

/// <summary>
/// The affiliate links a public page shows (<c>/api/v1/affiliates</c>, GR-09, RP.4.6). It takes no caller: who is
/// reading is not something it could vary an answer by.
/// </summary>
public interface IAffiliatePlacementFacade
{
    /// <summary>The links for a recipe, from its equipment's keys and its ingredients'.</summary>
    Task<OperationResult<AffiliateLinksServiceModel>> ForRecipeAsync(
        string? equipment, string? ingredients, CancellationToken cancellationToken);

    /// <summary>The active links among these ids, in the order asked for.</summary>
    Task<OperationResult<AffiliateLinksServiceModel>> ByIdAsync(string? ids, CancellationToken cancellationToken);
}

/// <summary>
/// The desk's affiliate links (<c>/api/v1/admin/commerce/affiliate-links</c>). The route's policy decides who may read
/// and who may write; every answer says whether this caller may change it.
/// </summary>
public interface IAffiliateDeskFacade
{
    Task<OperationResult<AffiliateDeskPageServiceModel>> ListAsync(
        string? state, string? kind, string? query, string? cursor, int? limit, CancellationToken cancellationToken);

    Task<OperationResult<AffiliateLinkDeskServiceModel>> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<OperationResult<AffiliateSubjectsServiceModel>> SubjectsAsync(
        string? kind, string? query, CancellationToken cancellationToken);

    Task<OperationResult<AffiliateLinkDeskServiceModel>> CreateAsync(
        CreateAffiliateLinkViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AffiliateLinkDeskServiceModel>> SaveAsync(
        Guid id, SaveAffiliateLinkViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AffiliateLinkDeskServiceModel>> TurnOffAsync(
        Guid id, AffiliateLinkStateViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AffiliateLinkDeskServiceModel>> TurnOnAsync(
        Guid id, AffiliateLinkStateViewModel input, CancellationToken cancellationToken);
}

/// <summary>Commerce's copy of Catalog's equipment and ingredients, kept by its events and its startup backfill.</summary>
public interface ICatalogSubjectFacade
{
    Task<(SubjectApplication Outcome, string? Problem)> ApplyTermAsync(
        TaxonomyTermChangedV1 term, CancellationToken cancellationToken);

    Task<(SubjectApplication Outcome, string? Problem)> ApplyIngredientAsync(
        IngredientChangedV1 ingredient, CancellationToken cancellationToken);

    /// <summary>Fills the copy from Catalog. Throws when Catalog cannot be reached; the caller retries.</summary>
    Task<int> BackfillAsync(CancellationToken cancellationToken);
}

/// <summary>Commerce's part of an account's deletion (PC-53).</summary>
public interface ICommerceErasureFacade
{
    /// <returns>How many recorded actions lost their actor.</returns>
    Task<int> EraseAccountAsync(string accountId, CancellationToken cancellationToken);
}

internal sealed class AffiliatePlacementFacade(IAffiliatePlacementBusiness placements) : IAffiliatePlacementFacade
{
    public Task<OperationResult<AffiliateLinksServiceModel>> ForRecipeAsync(
        string? equipment, string? ingredients, CancellationToken cancellationToken) =>
        placements.ForRecipeAsync(equipment, ingredients, cancellationToken);

    public Task<OperationResult<AffiliateLinksServiceModel>> ByIdAsync(string? ids, CancellationToken cancellationToken) =>
        placements.ByIdAsync(ids, cancellationToken);
}

internal sealed class AffiliateDeskFacade(IAffiliateLinkBusiness links, ICurrentCaller caller) : IAffiliateDeskFacade
{
    private bool Editable => caller.IsUser && caller.PlatformRoles.Contains(AffiliateRoles.Keeper, StringComparer.Ordinal);

    public Task<OperationResult<AffiliateDeskPageServiceModel>> ListAsync(
        string? state, string? kind, string? query, string? cursor, int? limit, CancellationToken cancellationToken) =>
        links.ListAsync(Editable, state, kind, query, cursor, limit, cancellationToken);

    public Task<OperationResult<AffiliateLinkDeskServiceModel>> GetAsync(Guid id, CancellationToken cancellationToken) =>
        links.GetAsync(Editable, id, cancellationToken);

    public Task<OperationResult<AffiliateSubjectsServiceModel>> SubjectsAsync(
        string? kind, string? query, CancellationToken cancellationToken) =>
        links.SubjectsAsync(kind, query, cancellationToken);

    public Task<OperationResult<AffiliateLinkDeskServiceModel>> CreateAsync(
        CreateAffiliateLinkViewModel input, CancellationToken cancellationToken) =>
        links.CreateAsync(input, cancellationToken);

    public Task<OperationResult<AffiliateLinkDeskServiceModel>> SaveAsync(
        Guid id, SaveAffiliateLinkViewModel input, CancellationToken cancellationToken) =>
        links.SaveAsync(id, input, cancellationToken);

    public Task<OperationResult<AffiliateLinkDeskServiceModel>> TurnOffAsync(
        Guid id, AffiliateLinkStateViewModel input, CancellationToken cancellationToken) =>
        links.SetStateAsync(id, input, AffiliateLinkStates.Off, cancellationToken);

    public Task<OperationResult<AffiliateLinkDeskServiceModel>> TurnOnAsync(
        Guid id, AffiliateLinkStateViewModel input, CancellationToken cancellationToken) =>
        links.SetStateAsync(id, input, AffiliateLinkStates.Active, cancellationToken);
}

internal sealed class CatalogSubjectFacade(ICatalogSubjectBusiness subjects) : ICatalogSubjectFacade
{
    public Task<(SubjectApplication Outcome, string? Problem)> ApplyTermAsync(
        TaxonomyTermChangedV1 term, CancellationToken cancellationToken) =>
        subjects.ApplyTermAsync(term, cancellationToken);

    public Task<(SubjectApplication Outcome, string? Problem)> ApplyIngredientAsync(
        IngredientChangedV1 ingredient, CancellationToken cancellationToken) =>
        subjects.ApplyIngredientAsync(ingredient, cancellationToken);

    public Task<int> BackfillAsync(CancellationToken cancellationToken) => subjects.BackfillAsync(cancellationToken);
}

internal sealed class CommerceErasureFacade(ICommerceErasureBusiness commerce) : ICommerceErasureFacade
{
    public Task<int> EraseAccountAsync(string accountId, CancellationToken cancellationToken) =>
        Guid.TryParse(accountId, out var account)
            ? commerce.EraseAccountAsync(account, cancellationToken)
            : Task.FromResult(0);
}

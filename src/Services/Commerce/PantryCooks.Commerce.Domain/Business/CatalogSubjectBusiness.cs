using Microsoft.Extensions.Logging;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Commerce.Domain.Data;
using PantryCooks.Commerce.Domain.Managers.CatalogSubjects;

namespace PantryCooks.Commerce.Domain.Business;

/// <summary>
/// Keeping the projection of Catalog's equipment and ingredients. Two ways in, one rule: a fact is applied when its
/// version is newer than what is held.
/// </summary>
internal interface ICatalogSubjectBusiness
{
    Task<(SubjectApplication Outcome, string? Problem)> ApplyTermAsync(
        TaxonomyTermChangedV1 term, CancellationToken cancellationToken);

    Task<(SubjectApplication Outcome, string? Problem)> ApplyIngredientAsync(
        IngredientChangedV1 ingredient, CancellationToken cancellationToken);

    /// <summary>Reads every equipment term and ingredient from Catalog. Throws when Catalog cannot be reached.</summary>
    /// <returns>How many changed something.</returns>
    Task<int> BackfillAsync(CancellationToken cancellationToken);
}

internal sealed class CatalogSubjectBusiness(
    ICatalogSubjectDataLayer subjects, ILogger<CatalogSubjectBusiness> logger) : ICatalogSubjectBusiness
{
    /// <summary>More pages than any catalogue will have: a read that never ends is a Catalog defect, reported.</summary>
    private const int MaxPages = 10_000;

    public async Task<(SubjectApplication Outcome, string? Problem)> ApplyTermAsync(
        TaxonomyTermChangedV1 term, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(term);

        return SubjectUpdate.FromTerm(
                term.TermId, term.Facet, term.Key, term.State, term.Version, term.Names, term.MergedIntoId) is { } update
            ? await ApplyAsync(update, cancellationToken).ConfigureAwait(false)
            : (SubjectApplication.NotOurs, null);
    }

    public Task<(SubjectApplication Outcome, string? Problem)> ApplyIngredientAsync(
        IngredientChangedV1 ingredient, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ingredient);

        return ApplyAsync(
            SubjectUpdate.FromIngredient(
                ingredient.IngredientId, ingredient.Key, ingredient.State, ingredient.MergedIntoId, ingredient.Version, ingredient.Names),
            cancellationToken);
    }

    public async Task<int> BackfillAsync(CancellationToken cancellationToken)
    {
        var equipment = await subjects.ReadCatalogEquipmentAsync(cancellationToken).ConfigureAwait(false);
        var changed = await ApplyAllAsync(equipment, cancellationToken).ConfigureAwait(false);
        string? after = null;

        for (var page = 0; page < MaxPages; page++)
        {
            var (found, next) = await subjects.ReadCatalogIngredientsAsync(after, cancellationToken).ConfigureAwait(false);
            changed += await ApplyAllAsync(found, cancellationToken).ConfigureAwait(false);

            // A page that does not move the cursor on would be read for ever.
            if (next is null || string.Equals(next, after, StringComparison.Ordinal))
            {
                return changed;
            }

            after = next;
        }

        logger.LogError("Catalog's ingredient read did not end after {Pages} pages; the backfill stopped there.", MaxPages);
        return changed;
    }

    private async Task<(SubjectApplication Outcome, string? Problem)> ApplyAsync(
        SubjectUpdate update, CancellationToken cancellationToken)
    {
        if (update.Problem() is { } problem)
        {
            return (SubjectApplication.Unprojectable, problem);
        }

        return await subjects.ApplyAsync([update], cancellationToken).ConfigureAwait(false) > 0
            ? (SubjectApplication.Applied, null)
            : (SubjectApplication.AlreadyCurrent, null);
    }

    private Task<int> ApplyAllAsync(IReadOnlyList<SubjectUpdate> found, CancellationToken cancellationToken)
    {
        var valid = new List<SubjectUpdate>(found.Count);
        foreach (var update in found)
        {
            if (update.Problem() is { } problem)
            {
                logger.LogError("Catalog listed something that cannot be projected ({Problem}); it is skipped.", problem);
                continue;
            }

            valid.Add(update);
        }

        return subjects.ApplyAsync(valid, cancellationToken);
    }
}

/// <summary>Commerce's part of an account's deletion (PC-53).</summary>
internal interface ICommerceErasureBusiness
{
    /// <returns>How many recorded actions lost their actor.</returns>
    Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken);
}

internal sealed class CommerceErasureBusiness(ICommerceErasureDataLayer commerce) : ICommerceErasureBusiness
{
    public Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
        commerce.EraseAccountAsync(accountId, cancellationToken);
}

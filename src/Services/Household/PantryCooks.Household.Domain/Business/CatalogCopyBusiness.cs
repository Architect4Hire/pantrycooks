using Microsoft.Extensions.Logging;
using PantryCooks.Household.Domain.Data;
using PantryCooks.Household.Domain.Managers.Catalog;

namespace PantryCooks.Household.Domain.Business;

/// <summary>
/// Keeping Household's copy of Catalog's ingredients and aisles (SL-04, RP.5.4). Two ways in, one rule: a fact is applied
/// when its version is newer than what is held, so the startup read and an event can meet in either order.
/// </summary>
internal interface ICatalogCopyBusiness
{
    Task<(CatalogApplication Outcome, string? Problem)> ApplyAsync(CatalogIngredientUpdate update, CancellationToken cancellationToken);

    /// <summary>Reads every aisle and ingredient from Catalog. Throws when Catalog cannot be reached.</summary>
    /// <returns>How many changed something.</returns>
    Task<int> BackfillAsync(CancellationToken cancellationToken);

    /// <summary>Reads Catalog's aisles again; how many changed. Throws when Catalog cannot be reached.</summary>
    Task<int> RefreshAislesAsync(CancellationToken cancellationToken);
}

internal sealed class CatalogCopyBusiness(ICatalogCopyDataLayer copy, ILogger<CatalogCopyBusiness> logger) : ICatalogCopyBusiness
{
    /// <summary>More pages than any catalogue will have: a read that never ends is a Catalog defect, reported.</summary>
    private const int MaxPages = 10_000;

    public async Task<(CatalogApplication Outcome, string? Problem)> ApplyAsync(
        CatalogIngredientUpdate update, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);
        if (update.Problem() is { } problem)
        {
            return (CatalogApplication.Unprojectable, problem);
        }

        return await copy.ApplyAsync([update], cancellationToken).ConfigureAwait(false) > 0
            ? (CatalogApplication.Applied, null)
            : (CatalogApplication.AlreadyCurrent, null);
    }

    public async Task<int> RefreshAislesAsync(CancellationToken cancellationToken)
    {
        var aisles = (await copy.ReadCatalogAislesAsync(cancellationToken).ConfigureAwait(false))
            .Where(aisle => !string.IsNullOrWhiteSpace(aisle.Key) && aisle.Key.Length <= CatalogCopyLimits.Key
                && !string.IsNullOrWhiteSpace(aisle.Name) && aisle.Name.Length <= CatalogCopyLimits.AisleName)
            .ToList();
        return await copy.ReplaceAislesAsync(aisles, cancellationToken).ConfigureAwait(false);
    }

    public async Task<int> BackfillAsync(CancellationToken cancellationToken)
    {
        var changed = await RefreshAislesAsync(cancellationToken).ConfigureAwait(false);
        string? after = null;

        for (var page = 0; page < MaxPages; page++)
        {
            var (found, next) = await copy.ReadCatalogIngredientsAsync(after, cancellationToken).ConfigureAwait(false);
            var valid = new List<CatalogIngredientUpdate>(found.Count);
            foreach (var update in found)
            {
                if (update.Problem() is { } problem)
                {
                    logger.LogError("Catalog listed an ingredient that cannot be kept ({Problem}); it is skipped.", problem);
                    continue;
                }

                valid.Add(update);
            }

            changed += await copy.ApplyAsync(valid, cancellationToken).ConfigureAwait(false);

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
}

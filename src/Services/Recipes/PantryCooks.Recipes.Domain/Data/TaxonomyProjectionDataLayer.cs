using PantryCooks.Recipes.Domain.Gateways.Catalog;
using PantryCooks.Recipes.Domain.Managers.Taxonomy;

namespace PantryCooks.Recipes.Domain.Data;

/// <summary>
/// The taxonomy projection's persistence operations (RP.1.6): applying one term from an event, and the backfill —
/// reading every term from Catalog and applying them together.
/// </summary>
internal interface ITaxonomyProjectionDataLayer
{
    /// <summary>Applies one term. False when the projection already holds that version or a newer one.</summary>
    Task<bool> ApplyAsync(TermUpdate update, CancellationToken cancellationToken);

    /// <summary>Every term Catalog holds, through its internal API.</summary>
    Task<IReadOnlyList<TermUpdate>> ReadCatalogAsync(CancellationToken cancellationToken);

    /// <summary>Applies every term in one save. How many were newer than what the projection held.</summary>
    Task<int> ApplyAllAsync(IReadOnlyList<TermUpdate> updates, CancellationToken cancellationToken);
}

internal sealed class TaxonomyProjectionDataLayer(
    ITaxonomyProjectionRepository taxonomy, ICatalogTaxonomyGateway catalog, RecipesDbContext context) : ITaxonomyProjectionDataLayer
{
    public async Task<bool> ApplyAsync(TermUpdate update, CancellationToken cancellationToken)
    {
        if (!await taxonomy.StageAsync(update, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public Task<IReadOnlyList<TermUpdate>> ReadCatalogAsync(CancellationToken cancellationToken) =>
        catalog.ListTermsAsync(cancellationToken);

    public async Task<int> ApplyAllAsync(IReadOnlyList<TermUpdate> updates, CancellationToken cancellationToken)
    {
        var applied = 0;

        foreach (var update in updates)
        {
            if (await taxonomy.StageAsync(update, cancellationToken).ConfigureAwait(false))
            {
                applied++;
            }
        }

        // One save, so the backfill is all or nothing: a failure part way leaves the projection as it was, and the
        // next attempt starts from there. A delivery that commits a term meanwhile makes this save's insert of it the
        // second writer, which fails the save; the caller tries again, and the guard then skips that term.
        if (applied > 0)
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return applied;
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PantryCooks.Recipes.Domain.Gateways.Catalog;
using PantryCooks.Recipes.Domain.Managers.Taxonomy;

namespace PantryCooks.Recipes.Domain.Data;

/// <summary>
/// The taxonomy projection's persistence operations (RP.1.6): applying one term from an event, and the backfill —
/// reading every term from Catalog and applying them together.
/// </summary>
internal interface ITaxonomyProjectionDataLayer
{
    /// <summary>
    /// Applies one term, and — when it says the term was merged — rewrites every recipe's reference to it in the same
    /// transaction (AD-04, RP.4.5). False when the projection already holds that version or a newer one.
    /// </summary>
    Task<bool> ApplyAsync(TermUpdate update, CancellationToken cancellationToken);

    /// <summary>Every term Catalog holds, through its internal API.</summary>
    Task<IReadOnlyList<TermUpdate>> ReadCatalogAsync(CancellationToken cancellationToken);

    /// <summary>Applies every term in one save. How many were newer than what the projection held.</summary>
    Task<int> ApplyAllAsync(IReadOnlyList<TermUpdate> updates, CancellationToken cancellationToken);
}

internal sealed class TaxonomyProjectionDataLayer(
    ITaxonomyProjectionRepository taxonomy,
    ICatalogTaxonomyGateway catalog,
    RecipesDbContext context,
    ILogger<TaxonomyProjectionDataLayer> logger) : ITaxonomyProjectionDataLayer
{
    public async Task<bool> ApplyAsync(TermUpdate update, CancellationToken cancellationToken)
    {
        if (!await taxonomy.StageAsync(update, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        await InOneTransactionAsync(async () =>
        {
            // The term first, so the row says `merged` and points at its survivor, then the recipes that carried it:
            // a rewrite that committed without the pointer would be impossible to tell from one that never ran.
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await RewriteAsync([update], cancellationToken).ConfigureAwait(false);
        }).ConfigureAwait(false);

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
            await InOneTransactionAsync(async () =>
            {
                await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

                // A merge the broker never delivered is made good by the backfill, references and all (PC-130).
                await RewriteAsync(updates, cancellationToken).ConfigureAwait(false);
            }).ConfigureAwait(false);
        }

        return applied;
    }

    /// <summary>Points every recipe that carried a merged term at the term that answers for it.</summary>
    private async Task RewriteAsync(IReadOnlyList<TermUpdate> updates, CancellationToken cancellationToken)
    {
        foreach (var merged in updates.Where(update => update.MergedIntoId is not null))
        {
            var moved = await taxonomy
                .RewriteReferencesAsync(merged.TermId, merged.MergedIntoId!.Value, cancellationToken)
                .ConfigureAwait(false);

            if (moved > 0)
            {
                logger.LogInformation(
                    "{Moved} recipes now carry {Survivor} where they carried the merged term {Merged}.",
                    moved, merged.MergedIntoId, merged.TermId);
            }
        }
    }

    /// <summary>
    /// Runs the writes in one transaction. A consumer already has one open on this context (the inbox row is written
    /// in it), so one is begun only where there is none — the backfill, which runs in a startup job of its own.
    /// </summary>
    private async Task InOneTransactionAsync(Func<Task> writes)
    {
        if (context.Database.CurrentTransaction is not null)
        {
            await writes().ConfigureAwait(false);
            return;
        }

        var strategy = context.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await context.Database.BeginTransactionAsync().ConfigureAwait(false);
            await writes().ConfigureAwait(false);
            await transaction.CommitAsync().ConfigureAwait(false);
        }).ConfigureAwait(false);
    }
}

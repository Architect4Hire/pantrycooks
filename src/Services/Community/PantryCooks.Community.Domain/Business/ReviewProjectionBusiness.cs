using Microsoft.Extensions.Options;
using PantryCooks.Community.Domain.Data;
using PantryCooks.Community.Domain.Gateways;
using PantryCooks.Community.Domain.Managers.Reviews;

namespace PantryCooks.Community.Domain.Business;

/// <summary>
/// Community's copy of the published recipes, and the nightly reconciliation of every recipe's figures (CM-03,
/// RP.3.7).
/// </summary>
/// <remarks>
/// The copy is applied by one rule — newer than what is held, or nothing — so an event and a fill can meet in any
/// order (<c>.claude/rules/messaging.md</c>, "Consuming").
/// </remarks>
internal interface IReviewProjectionBusiness
{
    Task<(bool Applied, string? Problem)> ApplyRecipeAsync(
        CommunityRecipeUpdate update, CancellationToken cancellationToken);

    Task<(bool Applied, string? Problem)> ApplyRecipeRemovalAsync(
        CommunityRecipeRemoval removal, CancellationToken cancellationToken);

    /// <summary>Fills the copy from Recipes until the fill has once completed, resuming where it stopped.</summary>
    Task<int> BackfillRecipesAsync(CancellationToken cancellationToken);

    /// <summary>One pass of the nightly reconciliation.</summary>
    Task<ReconcilePass> ReconcileAsync(CancellationToken cancellationToken);
}

internal sealed class ReviewProjectionBusiness(
    IReviewDataLayer reviews,
    IRecipesPublicationGateway recipes,
    IOptions<CommunityReviewOptions> options) : IReviewProjectionBusiness
{
    public async Task<(bool Applied, string? Problem)> ApplyRecipeAsync(
        CommunityRecipeUpdate update, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);

        return update.Problem() is { } problem
            ? (false, problem)
            : (await reviews.ApplyRecipeAsync(update, cancellationToken).ConfigureAwait(false), null);
    }

    public async Task<(bool Applied, string? Problem)> ApplyRecipeRemovalAsync(
        CommunityRecipeRemoval removal, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(removal);

        return removal.Problem() is { } problem
            ? (false, problem)
            : (await reviews.ApplyRecipeRemovalAsync(removal, cancellationToken).ConfigureAwait(false), null);
    }

    public async Task<int> BackfillRecipesAsync(CancellationToken cancellationToken)
    {
        // Filled once. Recipes' outbox delivers every change at least once, so a copy whose fill has completed is
        // kept current by the events; a fill that failed or was stopped part-way resumes after the last page it
        // committed, rather than being taken for finished (PC-179's rule).
        var progress = await reviews.RecipesBackfillAsync(cancellationToken).ConfigureAwait(false);
        if (progress?.CompletedAt is not null)
        {
            return 0;
        }

        var written = 0;
        var after = progress?.ResumeAfter;

        while (true)
        {
            var (page, next) = await recipes.ListPageAsync(after, cancellationToken).ConfigureAwait(false);

            // A recipe Recipes sends that Community cannot hold is left out rather than stopping the fill: its next
            // event is dead-lettered with the reason, where the monitoring sees it.
            written += await reviews.ApplyBackfillPageAsync(
                    [.. page.Where(recipe => recipe.Problem() is null)], next ?? after, completed: next is null,
                    cancellationToken)
                .ConfigureAwait(false);

            if (next is null)
            {
                return written;
            }

            after = next;
        }
    }

    public Task<ReconcilePass> ReconcileAsync(CancellationToken cancellationToken) =>
        reviews.ReconcileAsync(Math.Max(1, options.Value.ReconcileBatch), cancellationToken);
}

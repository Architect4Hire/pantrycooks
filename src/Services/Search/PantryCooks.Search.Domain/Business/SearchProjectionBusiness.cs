using PantryCooks.Search.Domain.Data;
using PantryCooks.Search.Domain.Managers.Projection;

namespace PantryCooks.Search.Domain.Business;

/// <summary>
/// Search's copies (RP.1.13): of every published recipe, from Recipes' event or its internal read; of Catalog's
/// ingredients and taxonomy terms, likewise. Every copy is applied by one rule — newer than what is held, or nothing —
/// so an event and a backfill can meet in any order.
/// </summary>
internal interface ISearchProjectionBusiness
{
    Task<(ProjectionOutcome Outcome, string? Problem)> ApplyRecipeAsync(RecipeUpdate update, CancellationToken cancellationToken);

    /// <summary>
    /// Takes a recipe that has left the public out of Search's copy and out of the index (RP.3.2). A removal no newer
    /// than what Search already knows changes nothing.
    /// </summary>
    Task<(ProjectionOutcome Outcome, string? Problem)> ApplyRecipeRemovalAsync(
        RecipeRemoval removal, CancellationToken cancellationToken);

    /// <summary>
    /// Copies one recipe's rating figures as Community says them (CM-03, RP.3.7). Figures no newer than the copy's
    /// change nothing.
    /// </summary>
    Task<(ProjectionOutcome Outcome, string? Problem)> ApplyRatingAsync(
        RatingUpdate update, CancellationToken cancellationToken);

    Task<(ProjectionOutcome Outcome, string? Problem)> ApplyIngredientAsync(IngredientUpdate update, CancellationToken cancellationToken);

    Task<(ProjectionOutcome Outcome, string? Problem)> ApplyTermAsync(TermUpdate update, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces Search's copy of the view leaderboard with a snapshot of Recipes' (RP.1.17, PC-202), which is the
    /// one signal the trending row is ranked on. A snapshot no newer than the copy's changes nothing.
    /// </summary>
    Task<(ProjectionOutcome Outcome, string? Problem)> ApplyViewRankingAsync(
        ViewRankingUpdate update, CancellationToken cancellationToken);

    /// <summary>
    /// Fills the copy of the recipes from Recipes until the fill has once completed, resuming where an earlier attempt
    /// stopped (PC-179); answers how many were written, 0 once it has completed.
    /// </summary>
    Task<int> BackfillRecipesAsync(CancellationToken cancellationToken);

    /// <summary>Brings the copies of Catalog's ingredients and terms up to date; answers how many changed.</summary>
    Task<int> BackfillCatalogAsync(CancellationToken cancellationToken);
}

internal sealed class SearchProjectionBusiness(ISearchDataLayer search) : ISearchProjectionBusiness
{
    public async Task<(ProjectionOutcome Outcome, string? Problem)> ApplyRecipeAsync(
        RecipeUpdate update, CancellationToken cancellationToken)
    {
        if (update.Problem() is { } problem)
        {
            return (ProjectionOutcome.Unprojectable, problem);
        }

        return await search.ApplyRecipesAsync([update], cancellationToken).ConfigureAwait(false) > 0
            ? (ProjectionOutcome.Applied, null)
            : (ProjectionOutcome.AlreadyCurrent, null);
    }

    public async Task<(ProjectionOutcome Outcome, string? Problem)> ApplyRecipeRemovalAsync(
        RecipeRemoval removal, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(removal);

        if (removal.Problem() is { } problem)
        {
            return (ProjectionOutcome.Unprojectable, problem);
        }

        return await search.RemoveRecipeAsync(removal, cancellationToken).ConfigureAwait(false)
            ? (ProjectionOutcome.Applied, null)
            : (ProjectionOutcome.AlreadyCurrent, null);
    }

    public async Task<(ProjectionOutcome Outcome, string? Problem)> ApplyRatingAsync(
        RatingUpdate update, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);

        if (update.Problem() is { } problem)
        {
            return (ProjectionOutcome.Unprojectable, problem);
        }

        return await search.ApplyRatingAsync(update, cancellationToken).ConfigureAwait(false)
            ? (ProjectionOutcome.Applied, null)
            : (ProjectionOutcome.AlreadyCurrent, null);
    }

    public async Task<(ProjectionOutcome Outcome, string? Problem)> ApplyIngredientAsync(
        IngredientUpdate update, CancellationToken cancellationToken)
    {
        if (update.Problem() is { } problem)
        {
            return (ProjectionOutcome.Unprojectable, problem);
        }

        return await search.ApplyIngredientsAsync([update], cancellationToken).ConfigureAwait(false) > 0
            ? (ProjectionOutcome.Applied, null)
            : (ProjectionOutcome.AlreadyCurrent, null);
    }

    public async Task<(ProjectionOutcome Outcome, string? Problem)> ApplyTermAsync(
        TermUpdate update, CancellationToken cancellationToken)
    {
        if (update.Problem() is { } problem)
        {
            return (ProjectionOutcome.Unprojectable, problem);
        }

        return await search.ApplyTermsAsync([update], cancellationToken).ConfigureAwait(false) > 0
            ? (ProjectionOutcome.Applied, null)
            : (ProjectionOutcome.AlreadyCurrent, null);
    }

    public async Task<(ProjectionOutcome Outcome, string? Problem)> ApplyViewRankingAsync(
        ViewRankingUpdate update, CancellationToken cancellationToken)
    {
        if (update.Problem() is { } problem)
        {
            return (ProjectionOutcome.Unprojectable, problem);
        }

        return await search.ApplyViewRankingAsync(update, cancellationToken).ConfigureAwait(false)
            ? (ProjectionOutcome.Applied, null)
            : (ProjectionOutcome.AlreadyCurrent, null);
    }

    public async Task<int> BackfillRecipesAsync(CancellationToken cancellationToken)
    {
        // Filled once per shape of the copy (PC-179, PC-198). Recipes' outbox delivers every change at least once, so a
        // copy whose fill has completed is kept current by the events; reading a million recipes on every start would buy
        // nothing. A fill that failed or was stopped part-way resumes after the last page it committed, rather than being
        // taken for finished — and a copy that has gained a fact every message already carries is filled once more,
        // under its own name, because a recipe that has not changed since would never send it.
        var progress = await search.RecipesBackfillAsync(cancellationToken).ConfigureAwait(false);
        if (progress?.CompletedAt is not null)
        {
            return 0;
        }

        var written = 0;
        var after = progress?.ResumeAfter;
        while (true)
        {
            var (recipes, next) = await search.PublishedRecipesPageAsync(after, cancellationToken).ConfigureAwait(false);

            // A recipe Recipes sends that Search cannot hold is left out rather than stopping the fill: its next event
            // is dead-lettered with the reason, where the monitoring sees it.
            written += await search.ApplyBackfillPageAsync(
                [.. recipes.Where(recipe => recipe.Problem() is null)], next ?? after, completed: next is null, cancellationToken)
                .ConfigureAwait(false);

            if (next is null)
            {
                return written;
            }

            after = next;
        }
    }

    public async Task<int> BackfillCatalogAsync(CancellationToken cancellationToken)
    {
        var changed = 0;
        string? afterKey = null;
        do
        {
            var (ingredients, next) = await search.CatalogIngredientsPageAsync(afterKey, cancellationToken).ConfigureAwait(false);
            changed += await search.ApplyIngredientsAsync([.. ingredients.Where(ingredient => ingredient.Problem() is null)], cancellationToken)
                .ConfigureAwait(false);
            afterKey = next;
        }
        while (afterKey is not null);

        var terms = await search.CatalogTermsAsync(cancellationToken).ConfigureAwait(false);
        changed += await search.ApplyTermsAsync([.. terms.Where(term => term.Problem() is null)], cancellationToken).ConfigureAwait(false);

        return changed;
    }
}

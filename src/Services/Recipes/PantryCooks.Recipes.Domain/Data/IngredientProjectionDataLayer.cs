using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Recipes.Domain.Gateways.Catalog;
using PantryCooks.Recipes.Domain.Managers.Ingredients;
using PantryCooks.Recipes.Domain.Managers.Tags;

namespace PantryCooks.Recipes.Domain.Data;

/// <summary>
/// The ingredient projection's persistence operations (RP.1.8, PC-141): applying one ingredient from an event, and the
/// backfill — reading every ingredient from Catalog a page at a time and applying each page together.
/// </summary>
internal interface IIngredientProjectionDataLayer
{
    /// <summary>Applies one ingredient. False when the projection already holds that version or a newer one.</summary>
    Task<bool> ApplyAsync(IngredientUpdate update, CancellationToken cancellationToken);

    /// <summary>One page of every ingredient Catalog holds, after <paramref name="afterKey"/>, through its internal API.</summary>
    Task<(IReadOnlyList<IngredientUpdate> Ingredients, string? NextAfter)> ReadCatalogPageAsync(
        string? afterKey, CancellationToken cancellationToken);

    /// <summary>Applies one page in one save. How many were newer than what the projection held.</summary>
    Task<int> ApplyPageAsync(IReadOnlyList<IngredientUpdate> updates, CancellationToken cancellationToken);
}

internal sealed class IngredientProjectionDataLayer(
    IIngredientProjectionRepository ingredients,
    ICatalogIngredientGateway catalog,
    RecipesDbContext context,
    IClock clock)
    : IIngredientProjectionDataLayer
{
    public async Task<bool> ApplyAsync(IngredientUpdate update, CancellationToken cancellationToken)
    {
        var staged = await ingredients.StageAsync(update, cancellationToken).ConfigureAwait(false);
        if (!staged.Applied)
        {
            return false;
        }

        if (staged.FactsChanged)
        {
            await QueueTagRefreshAsync(update.Id, cancellationToken).ConfigureAwait(false);
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public Task<(IReadOnlyList<IngredientUpdate> Ingredients, string? NextAfter)> ReadCatalogPageAsync(
        string? afterKey, CancellationToken cancellationToken) =>
        catalog.ListPageAsync(afterKey, cancellationToken);

    public async Task<int> ApplyPageAsync(IReadOnlyList<IngredientUpdate> updates, CancellationToken cancellationToken)
    {
        var applied = 0;

        foreach (var update in updates)
        {
            var staged = await ingredients.StageAsync(update, cancellationToken).ConfigureAwait(false);
            if (!staged.Applied)
            {
                continue;
            }

            applied++;
            if (staged.FactsChanged)
            {
                await QueueTagRefreshAsync(update.Id, cancellationToken).ConfigureAwait(false);
            }
        }

        // One save a page, so a failure part way leaves every earlier page applied and this one as it was; the next
        // attempt starts again and the guard skips what is already current (PC-130's rule, page by page).
        if (applied > 0)
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        context.ChangeTracker.Clear();
        return applied;
    }

    /// <summary>
    /// Queues the ingredient for <c>RecipeTagRefreshSweep</c> (RP.1.16, PC-197), in the caller's own save: its
    /// published recipes have to say their diet tags and allergen flags again, because the answers those rest on have
    /// moved and nothing in the recipes themselves has.
    /// </summary>
    /// <remarks>
    /// A further change while a pass is running clears the place that pass had reached: the recipes it has already
    /// been through carry the answers it started with, so it has to begin again.
    /// </remarks>
    private async Task QueueTagRefreshAsync(Guid ingredientId, CancellationToken cancellationToken)
    {
        var queued = await context.RecipeTagRefreshes
            .SingleOrDefaultAsync(refresh => refresh.IngredientId == ingredientId, cancellationToken)
            .ConfigureAwait(false);

        if (queued is null)
        {
            context.RecipeTagRefreshes.Add(new RecipeTagRefresh { IngredientId = ingredientId, QueuedAt = clock.UtcNow });
            return;
        }

        queued.QueuedAt = clock.UtcNow;
        queued.ResumeAfterRecipeId = null;
    }
}

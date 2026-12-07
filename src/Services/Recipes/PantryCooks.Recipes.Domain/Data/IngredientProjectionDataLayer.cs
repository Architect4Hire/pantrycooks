using PantryCooks.Recipes.Domain.Gateways.Catalog;
using PantryCooks.Recipes.Domain.Managers.Ingredients;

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
    IIngredientProjectionRepository ingredients, ICatalogIngredientGateway catalog, RecipesDbContext context)
    : IIngredientProjectionDataLayer
{
    public async Task<bool> ApplyAsync(IngredientUpdate update, CancellationToken cancellationToken)
    {
        if (!await ingredients.StageAsync(update, cancellationToken).ConfigureAwait(false))
        {
            return false;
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
            if (await ingredients.StageAsync(update, cancellationToken).ConfigureAwait(false))
            {
                applied++;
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
}

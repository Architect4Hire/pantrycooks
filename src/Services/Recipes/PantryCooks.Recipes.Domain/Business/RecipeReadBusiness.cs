using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain.Data;
using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Domain.Business;

/// <summary>
/// Reading a recipe by its slug, for anyone. Only a published recipe is ever answered, and a retired slug answers
/// the recipe it was renamed from naming the slug that was asked for (RC-01). Given a serving count, its ingredient
/// lines are scaled to it (RP.2.1, CK-01); the count is the facade's to check.
/// </summary>
internal interface IRecipeReadBusiness
{
    Task<OperationResult<RecipeServiceModel>> GetBySlugAsync(
        string? slug, int? servings, string? units, CancellationToken cancellationToken);

    /// <summary>
    /// A published recipe's lines as a shopping list takes them (SL-01, RP.5.2), from the same read a page draws, or
    /// null when no published recipe has that id.
    /// </summary>
    Task<RecipeShoppingV1?> ForShoppingAsync(Guid recipeId, int? servings, string? units, CancellationToken cancellationToken);
}

internal sealed class RecipeReadBusiness(IRecipeDataLayer recipes) : IRecipeReadBusiness
{
    public async Task<OperationResult<RecipeServiceModel>> GetBySlugAsync(
        string? slug, int? servings, string? units, CancellationToken cancellationToken)
    {
        var asked = slug?.Trim().ToLowerInvariant();

        // A slug that is not one cannot name a recipe, so it is answered as a recipe that is not there rather than
        // as a bad request: a visitor following a mangled link is not asking a malformed question, and the two
        // answers must not tell them apart.
        if (!RecipeSlugs.IsWellFormed(asked))
        {
            return NotFound();
        }

        var owner = await recipes.FindSlugAsync(asked!, cancellationToken).ConfigureAwait(false);
        if (owner is null)
        {
            return NotFound();
        }

        var recipe = owner.IsCurrent
            ? await recipes.FindPublishedBySlugAsync(asked!, cancellationToken).ConfigureAwait(false)
            : await recipes.FindPublishedByIdAsync(owner.RecipeId, cancellationToken).ConfigureAwait(false);

        // A draft, a hidden or a retired recipe answers exactly as one that does not exist, so a visitor cannot
        // probe for what is being written (.claude/rules/tenancy.md, "Resolution").
        return recipe is null
            ? NotFound()
            : RecipeMapping.ToPublicModel(recipe, redirectedFromSlug: owner.IsCurrent ? null : asked, servings, units);
    }

    public async Task<RecipeShoppingV1?> ForShoppingAsync(
        Guid recipeId, int? servings, string? units, CancellationToken cancellationToken) =>
        await recipes.FindPublishedByIdAsync(recipeId, cancellationToken).ConfigureAwait(false) is { } recipe
            ? RecipeShopping.From(RecipeMapping.ToPublicModel(recipe, redirectedFromSlug: null, servings, units))
            : null;

    private static OperationError NotFound() =>
        OperationError.Of(RecipeErrorCodes.RecipeNotFound, "There is no such recipe.");
}

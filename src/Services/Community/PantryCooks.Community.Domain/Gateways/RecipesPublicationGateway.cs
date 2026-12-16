using PantryCooks.Community.Domain.Managers.Reviews;
using PantryCooks.Recipes.Contracts;

namespace PantryCooks.Community.Domain.Gateways;

/// <summary>
/// Recipes' internal read of every published recipe (CM-03, RP.3.7), through Recipes' own typed client: what an empty
/// copy is filled from, as Search fills its own (PC-179). Another PantryCooks service is an external system
/// (<c>.claude/rules/backend.md</c>, "Repository and Gateway").
/// </summary>
/// <remarks>
/// One synchronous hop, made when the service starts and never inside anybody's request
/// (<c>.claude/rules/services.md</c>, "Communication"). A Recipes that cannot be reached is retried by the fill's own
/// host; Community answers meanwhile, and a rating for a recipe the copy has not reached yet is refused as
/// <c>community.review.recipe.not_found</c> until it has.
/// </remarks>
internal interface IRecipesPublicationGateway
{
    Task<(IReadOnlyList<CommunityRecipeUpdate> Recipes, Guid? NextAfter)> ListPageAsync(
        Guid? after, CancellationToken cancellationToken);
}

internal sealed class RecipesPublicationGateway(RecipesInternalClient recipes) : IRecipesPublicationGateway
{
    public async Task<(IReadOnlyList<CommunityRecipeUpdate> Recipes, Guid? NextAfter)> ListPageAsync(
        Guid? after, CancellationToken cancellationToken)
    {
        var page = await recipes.GetPublishedRecipesAsync(after, cancellationToken).ConfigureAwait(false);

        return (
            [.. (page.Recipes ?? [])
                .Where(recipe => recipe is not null)
                .Select(recipe => new CommunityRecipeUpdate(
                    recipe.RecipeId,
                    recipe.Revision,
                    recipe.Title ?? string.Empty,
                    recipe.Slug ?? string.Empty,
                    recipe.PublishedAt,
                    recipe.AuthorAccountId))],
            page.NextAfter);
    }
}

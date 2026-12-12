using PantryCooks.Recipes.Contracts;
using PantryCooks.Search.Domain.Managers.Projection;

namespace PantryCooks.Search.Domain.Gateways;

/// <summary>
/// Recipes' internal read of every published recipe (RP.1.13, PC-179), through Recipes' own typed client: what an empty
/// copy is filled from. Another PantryCooks service is an external system (<c>.claude/rules/backend.md</c>).
/// </summary>
internal interface IRecipesPublicationGateway
{
    Task<(IReadOnlyList<RecipeUpdate> Recipes, Guid? NextAfter)> ListPageAsync(Guid? after, CancellationToken cancellationToken);
}

internal sealed class RecipesPublicationGateway(RecipesInternalClient recipes) : IRecipesPublicationGateway
{
    public async Task<(IReadOnlyList<RecipeUpdate> Recipes, Guid? NextAfter)> ListPageAsync(
        Guid? after, CancellationToken cancellationToken)
    {
        var page = await recipes.GetPublishedRecipesAsync(after, cancellationToken).ConfigureAwait(false);
        return ([.. (page.Recipes ?? []).Where(recipe => recipe is not null).Select(RecipeUpdate.From)], page.NextAfter);
    }
}

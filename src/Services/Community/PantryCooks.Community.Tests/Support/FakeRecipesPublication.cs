using PantryCooks.Community.Domain.Gateways;
using PantryCooks.Community.Domain.Managers.Reviews;

namespace PantryCooks.Community.Tests.Support;

/// <summary>
/// Recipes' internal read of the published recipes, as the fill of Community's copy sees it (RP.3.7). A test puts
/// recipes in it; the fill reads them a page at a time, as it would from Recipes.
/// </summary>
public sealed class FakeRecipesPublication : IRecipesPublicationGateway
{
    /// <summary>How many recipes one page holds, so a test can prove the fill pages at all.</summary>
    public const int PageSize = 2;

    private readonly List<CommunityRecipeUpdate> published = [];

    /// <summary>How many pages the fill has asked for.</summary>
    public int Reads { get; private set; }

    /// <summary>What Recipes answers with, if anything; set to make the fill fail.</summary>
    public Exception? Failure { get; set; }

    /// <summary>How many pages Recipes answers before it stops, or null for all of them.</summary>
    public int? FailAfterReads { get; set; }

    /// <summary>Adds one published recipe to what Recipes would answer.</summary>
    public void Add(Guid recipeId, long revision = 1, string title = "A cook's soup", string slug = "a-cooks-soup") =>
        published.Add(new CommunityRecipeUpdate(recipeId, revision, title, slug, DateTimeOffset.UnixEpoch));

    Task<(IReadOnlyList<CommunityRecipeUpdate> Recipes, Guid? NextAfter)> IRecipesPublicationGateway.ListPageAsync(
        Guid? after, CancellationToken cancellationToken)
    {
        Reads++;

        if (Failure is { } failure)
        {
            throw failure;
        }

        if (FailAfterReads is { } ceiling && Reads > ceiling)
        {
            throw new HttpRequestException("Recipes did not answer.");
        }

        var ordered = published.OrderBy(recipe => recipe.RecipeId).ToList();
        var from = after is { } id ? ordered.FindIndex(recipe => recipe.RecipeId == id) + 1 : 0;
        var page = ordered.Skip(from).Take(PageSize).ToList();
        var next = ordered.Count > from + page.Count && page.Count > 0 ? page[^1].RecipeId : (Guid?)null;

        return Task.FromResult<(IReadOnlyList<CommunityRecipeUpdate>, Guid?)>((page, next));
    }
}

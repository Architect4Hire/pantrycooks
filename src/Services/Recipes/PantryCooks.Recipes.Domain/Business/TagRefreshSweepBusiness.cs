using PantryCooks.Recipes.Domain.Data;

namespace PantryCooks.Recipes.Domain.Business;

/// <summary>
/// Publishes a recipe's diet tags and allergen flags again when the Catalog answers they are computed from have
/// changed (RP.1.16, PC-197).
/// </summary>
/// <remarks>
/// The tags are worked out on every read and stored nowhere (PC-149), so a correction to what an ingredient contains
/// changes nothing in the recipe and raises no event of its own. Without this pass, Search's index — and any later
/// consumer's copy — would go on saying a recipe is free of milk after Catalog has said it is not, which is the one
/// kind of staleness <c>.claude/rules/recipes.md</c> does not allow.
/// </remarks>
internal interface ITagRefreshSweepBusiness
{
    /// <summary>
    /// One pass over every queued ingredient, a page of recipes at a time, oldest queued first. How many recipes were
    /// published again.
    /// </summary>
    Task<int> SweepAsync(CancellationToken cancellationToken);
}

internal sealed class TagRefreshSweepBusiness(IRecipeDataLayer recipes) : ITagRefreshSweepBusiness
{
    /// <summary>How many recipes one page re-publishes, and so how many events one transaction writes.</summary>
    internal const int PageSize = 100;

    /// <summary>
    /// More pages than any catalogue change will need: a pass that does not end is a defect, stopped rather than left
    /// to run. At <see cref="PageSize"/> it covers a million recipes in one pass.
    /// </summary>
    internal const int MaxPages = 10_000;

    public async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        var published = 0;

        for (var page = 0; page < MaxPages; page++)
        {
            var (count, more) = await recipes.RefreshTagsPageAsync(PageSize, cancellationToken).ConfigureAwait(false);
            published += count;

            if (!more)
            {
                return published;
            }
        }

        return published;
    }
}

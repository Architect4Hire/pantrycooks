using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Recipes.Domain.Data;
using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Domain.Business;

/// <summary>
/// The recipes' sitemap (RP.1.12, NF-06): which recipes a crawler is told about, a page at a time. What is listed is
/// the repository's one query (PC-170); this decides the pages.
/// </summary>
internal interface IRecipeSitemapBusiness
{
    Task<OperationResult<RecipeSitemapIndexServiceModel>> GetIndexAsync(CancellationToken cancellationToken);

    Task<OperationResult<RecipeSitemapPageServiceModel>> GetPageAsync(int page, CancellationToken cancellationToken);
}

internal sealed class RecipeSitemapBusiness(IRecipeDataLayer recipes, RecipeSitemapPaging paging) : IRecipeSitemapBusiness
{
    private int PageSize => Math.Clamp(paging.PageSize, 1, RecipeSitemapPaging.ProtocolMaximum);

    public async Task<OperationResult<RecipeSitemapIndexServiceModel>> GetIndexAsync(CancellationToken cancellationToken)
    {
        var pages = await recipes.ListSitemapPagesAsync(PageSize, cancellationToken).ConfigureAwait(false);
        return new RecipeSitemapIndexServiceModel(
            PageSize,
            [.. pages.Select((lastModified, index) => new RecipeSitemapPageSummaryServiceModel(index + 1, lastModified))]);
    }

    public async Task<OperationResult<RecipeSitemapPageServiceModel>> GetPageAsync(int page, CancellationToken cancellationToken)
    {
        // A page whose first recipe would sit past int's range is past the last page: there are never that many
        // recipes, and working its offset out in int would wrap to a negative one (the review, PC-169).
        if (page < 1 || (long)(page - 1) * PageSize > int.MaxValue)
        {
            return NotFound();
        }

        var rows = await recipes.ListSitemapPageAsync(page, PageSize, cancellationToken).ConfigureAwait(false);

        // A page past the last one is not there, rather than an empty page a crawler would keep asking for. Page 1
        // of an empty sitemap is not there either: the index names no pages.
        return rows.Count == 0
            ? NotFound()
            : new RecipeSitemapPageServiceModel(
                page, [.. rows.Select(row => new RecipeSitemapEntryServiceModel(row.Slug, row.UpdatedAt))]);
    }

    private static OperationError NotFound() =>
        OperationError.Of(RecipeErrorCodes.SitemapPageNotFound, "There is no such page of the sitemap.");
}

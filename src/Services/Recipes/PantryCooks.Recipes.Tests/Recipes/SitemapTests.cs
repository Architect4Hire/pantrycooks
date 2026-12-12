using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Recipes;

/// <summary>
/// The recipes' sitemap (RP.1.12, NF-06): published recipes whose canonical page is PantryCooks' own, each once under
/// its current slug, a page at a time. Every case of "never in a sitemap" — a draft, a submission, a hidden or a
/// retired recipe, a private copy, a syndicated recipe — has its test here (<c>.claude/rules/seo-ssr.md</c>).
/// </summary>
public class SitemapTests
{
    private static CancellationToken None => CancellationToken.None;

    private static async Task<List<string>> ListedAsync(RecipesHost recipes)
    {
        var index = await recipes.Sitemap(facade => facade.GetIndexAsync(None));
        Assert.True(index.Succeeded, index.Error?.Code);

        var slugs = new List<string>();
        foreach (var page in index.Value!.Pages)
        {
            var read = await recipes.Sitemap(facade => facade.GetPageAsync(page.Page, None));
            Assert.True(read.Succeeded, read.Error?.Code);
            slugs.AddRange(read.Value!.Entries.Select(entry => entry.Slug));
        }

        return slugs;
    }

    [Fact]
    public async Task A_published_editorial_recipe_is_listed_once_under_its_current_slug()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var published = await recipes.PublishedAsync("Weeknight Chicken Traybake", "weeknight-traybake");
        var renamed = await recipes.RenameAsync(published, "weeknight-chicken-traybake");
        Assert.True(renamed.Succeeded, renamed.Error?.Code);

        // The retired slug still answers the page, with a 301; a sitemap names only the URL it redirects to.
        Assert.Equal(["weeknight-chicken-traybake"], await ListedAsync(recipes));
    }

    [Theory]
    [InlineData(RecipeStatuses.Draft)]
    [InlineData(RecipeStatuses.Submitted)]
    [InlineData(RecipeStatuses.InReview)]
    [InlineData(RecipeStatuses.Hidden)]
    [InlineData(RecipeStatuses.Retired)]
    public async Task A_recipe_that_is_not_published_is_never_listed(string status)
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var listed = await recipes.PublishedAsync("Listed", "listed");
        var unlisted = await recipes.PublishedAsync("Not Listed", "not-listed");
        await recipes.ForceStatusAsync(unlisted.Id, status);

        Assert.Equal([listed.Slug], await ListedAsync(recipes));
    }

    [Theory]
    [InlineData(RecipeSources.Imported)]
    [InlineData(RecipeSources.AiAdapted)]
    public async Task A_private_copy_is_never_listed_even_when_its_row_claims_to_be_published(string source)
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var listed = await recipes.PublishedAsync("Listed", "listed");
        var copy = await recipes.PublishedAsync("A Private Copy", "a-private-copy");

        // What no route can do, written straight to the row: an account's own copy marked published (PC-136).
        await recipes.ForceSourceAsync(copy.Id, source, RecipeStatuses.Published);

        Assert.Equal([listed.Slug], await ListedAsync(recipes));
    }

    [Fact]
    public async Task A_syndicated_recipe_is_not_listed_because_its_canonical_page_is_its_sources()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var listed = await recipes.PublishedAsync("Listed", "listed");
        var syndicated = await recipes.PublishedAsync("From PantryPress", "from-pantrypress");
        await recipes.ForceSourceAsync(syndicated.Id, RecipeSources.PantryPress, RecipeStatuses.Published);

        Assert.Equal([listed.Slug], await ListedAsync(recipes));
    }

    [Theory]
    [InlineData(RecipeSources.Community)]
    [InlineData(RecipeSources.CreatorPantry)]
    public async Task A_published_community_or_creatorpantry_recipe_is_listed(string source)
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var published = await recipes.PublishedAsync("Shared", "shared");
        await recipes.ForceSourceAsync(published.Id, source, RecipeStatuses.Published);

        Assert.Equal(["shared"], await ListedAsync(recipes));
    }

    [Fact]
    public async Task Pages_hold_recipes_in_publication_order_and_say_their_latest_change()
    {
        await using var recipes = await RecipesHost.CreateAsync(services =>
            services.Replace(ServiceDescriptor.Singleton(new RecipeSitemapPaging(2))));

        var slugs = new List<string>();
        var publishedAt = new List<DateTimeOffset>();
        foreach (var name in new[] { "one", "two", "three", "four", "five" })
        {
            recipes.Host.Clock.Advance(TimeSpan.FromHours(1));
            slugs.Add((await recipes.PublishedAsync($"Recipe {name}", $"recipe-{name}")).Slug);
            publishedAt.Add(recipes.Host.Clock.UtcNow);
        }

        var index = await recipes.Sitemap(facade => facade.GetIndexAsync(None));
        Assert.Equal(2, index.Value!.PageSize);
        Assert.Equal([1, 2, 3], index.Value.Pages.Select(page => page.Page));
        // Each page's date is its latest recipe's last change: here, its second recipe's publication.
        Assert.Equal([publishedAt[1], publishedAt[3], publishedAt[4]], index.Value.Pages.Select(page => page.LastModified));

        Assert.Equal(slugs, await ListedAsync(recipes));

        var second = await recipes.Sitemap(facade => facade.GetPageAsync(2, None));
        Assert.Equal(["recipe-three", "recipe-four"], second.Value!.Entries.Select(entry => entry.Slug));
        Assert.Equal([publishedAt[2], publishedAt[3]], second.Value.Entries.Select(entry => entry.LastModified));
    }

    [Fact]
    public async Task A_count_that_fills_its_last_page_exactly_has_no_empty_page_after_it()
    {
        await using var recipes = await RecipesHost.CreateAsync(services =>
            services.Replace(ServiceDescriptor.Singleton(new RecipeSitemapPaging(2))));
        foreach (var name in new[] { "one", "two", "three", "four" })
        {
            await recipes.PublishedAsync($"Recipe {name}", $"recipe-{name}");
        }

        var index = await recipes.Sitemap(facade => facade.GetIndexAsync(None));

        Assert.Equal([1, 2], index.Value!.Pages.Select(page => page.Page));
        Assert.Equal(2, (await recipes.Sitemap(facade => facade.GetPageAsync(2, None))).Value!.Entries.Count);
        Assert.Equal(
            RecipeErrorCodes.SitemapPageNotFound,
            (await recipes.Sitemap(facade => facade.GetPageAsync(3, None))).Error?.Code);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(2)]
    // Pages whose offset would wrap in int at 50,000 a page: past the last page, not a failed read (the review).
    [InlineData(42_951)]
    [InlineData(int.MaxValue)]
    public async Task A_page_outside_the_sitemap_is_not_found(int page)
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.PublishedAsync("Only One", "only-one");

        var read = await recipes.Sitemap(facade => facade.GetPageAsync(page, None));

        Assert.Equal(RecipeErrorCodes.SitemapPageNotFound, read.Error?.Code);
    }

    [Fact]
    public async Task An_empty_sitemap_names_no_pages_and_its_first_page_is_not_found()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel("A Draft", "a-draft", null, null, null), None));

        var index = await recipes.Sitemap(facade => facade.GetIndexAsync(None));

        Assert.Empty(index.Value!.Pages);
        Assert.Equal(
            RecipeErrorCodes.SitemapPageNotFound,
            (await recipes.Sitemap(facade => facade.GetPageAsync(1, None))).Error?.Code);
    }

    [Fact]
    public void An_entry_carries_nothing_but_a_slug_and_a_date()
    {
        // Built on the page host's canonical origin, so nothing else is the service's to say; and nothing that names
        // an account, a state or a source.
        var fields = typeof(RecipeSitemapEntryServiceModel).GetProperties().Select(property => property.Name).Order();
        Assert.Equal(["LastModified", "Slug"], fields);
    }
}

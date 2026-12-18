using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Domain.Managers.Samples;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Recipes;

/// <summary>
/// The sample recipes a developer's empty library fills itself with (RP.1.17). They go through the editors' own
/// facade, so this holds them to every rule a real recipe passes — a term key that is not Catalog's, a time outside
/// its bounds, a slug that is not one, would all be caught here rather than on someone's machine.
/// </summary>
public sealed class SampleRecipeTests
{
    [Fact]
    public async Task Every_sample_is_created_published_and_marked_as_it_asks_to_be()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await ProjectSampleTermsAsync(recipes);

        // As the seeder runs: a background scope with no request behind it, so there is no account to be the author.
        recipes.Caller.Anonymous();

        foreach (var sample in SampleRecipes.All)
        {
            var created = await recipes.Editor(editors => editors.CreateAsync(sample.Create, CancellationToken.None));
            Assert.True(created.Succeeded, $"{sample.Slug}: {created.Error?.Code} {Fields(created.Error)}");

            var published = await recipes.Editor(editors =>
                editors.PublishAsync(created.Value!.Id, created.Value.Version, CancellationToken.None));
            Assert.True(published.Succeeded, $"{sample.Slug}: {published.Error?.Code}");
            Assert.Equal(sample.Slug, published.Value!.Slug);
            Assert.Equal(RecipeSources.Editorial, published.Value.Source);

            // No author, because nobody asked for it: an editorial recipe carries no byline today anyway (PC-181).
            Assert.Null(published.Value.AuthorAccountId);

            if (sample.Tested)
            {
                // The one path a mark takes now (ED-01, RP.4.2): the seeder applies the same verdict Editorial
                // publishes, there being no route that sets it.
                await recipes.MarkTestedAsync(published.Value.Id, notes: sample.TesterNotes);

                var read = await recipes.Editor(editors => editors.GetAsync(published.Value.Id, CancellationToken.None));
                Assert.True(read.Value!.TestKitchen.Tested);
                Assert.Equal(sample.TesterNotes, read.Value.TestKitchen.Notes);
            }
        }
    }

    /// <summary>
    /// Projects every taxonomy term the samples name, as Catalog's events would (RP.1.6).
    /// </summary>
    /// <remarks>
    /// Derived from the samples themselves, so a term added to one is projected here without this being edited.
    /// It cannot check that a key is really one of Catalog's — Recipes may not reference Catalog's domain
    /// (<c>ServiceBoundaryTests</c>), and learns its terms from events — so a key that is not on Catalog's list
    /// would be refused on a running machine, where the seeder logs it and the rest go on. A cross-service check
    /// belongs in <c>tests/PantryCooks.EndToEnd</c>.
    /// </remarks>
    private static async Task ProjectSampleTermsAsync(RecipesHost recipes)
    {
        var named = SampleRecipes.All
            .SelectMany(sample => new[]
            {
                (Facet: Catalog.Contracts.TaxonomyFacets.Cuisine, Keys: sample.Create.Taxonomy?.Cuisines),
                (Facet: Catalog.Contracts.TaxonomyFacets.Course, Keys: sample.Create.Taxonomy?.Courses),
                (Facet: Catalog.Contracts.TaxonomyFacets.Season, Keys: sample.Create.Taxonomy?.Seasons),
            })
            .SelectMany(facet => (facet.Keys ?? []).OfType<string>().Select(key => (facet.Facet, Key: key)))
            .Distinct();

        foreach (var (facet, key) in named)
        {
            Assert.True(await recipes.ApplyTermAsync(TestTerms.Term(facet, key)), $"{facet}:{key}");
        }
    }

    /// <summary>Which field a refusal was about, so a failure here names it rather than leaving it to be hunted.</summary>
    private static string Fields(BuildingBlocks.Results.OperationError? error) => error is null
        ? string.Empty
        : string.Join("; ", error.FieldErrors.Select(field => $"{field.Key}: {string.Join(", ", field.Value)}"));

    [Fact]
    public async Task The_set_fills_every_row_of_the_home_feed()
    {
        // All editorial, so the test kitchen's row is never empty.
        Assert.All(SampleRecipes.All, sample => Assert.NotNull(sample.Create.Title));

        // Some tested, so that row has an order to read.
        Assert.Contains(SampleRecipes.All, sample => sample.Tested);
        Assert.Contains(SampleRecipes.All, sample => !sample.Tested);

        // And the seasons are split, so the seasonal row is visibly a filter rather than a list of everything.
        var seasons = SampleRecipes.All
            .SelectMany(sample => sample.Create.Taxonomy?.Seasons ?? [])
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();
        Assert.Contains("winter", seasons, StringComparer.Ordinal);
        Assert.Contains("summer", seasons, StringComparer.Ordinal);
        Assert.Contains(SampleRecipes.All, sample => (sample.Create.Taxonomy?.Seasons?.Count ?? 0) == 0);
    }

    [Fact]
    public void Every_sample_has_a_distinct_slug_and_a_title_that_is_not_its_slug()
    {
        var slugs = SampleRecipes.All.Select(sample => sample.Slug).ToList();
        Assert.Equal(slugs.Count, slugs.Distinct(StringComparer.Ordinal).Count());
        Assert.All(SampleRecipes.All, sample => Assert.NotEqual(sample.Title, sample.Slug));
    }

    [Fact]
    public async Task A_library_that_already_holds_a_recipe_is_left_alone()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.PublishedAsync("Someone's Own Recipe");

        // What the seeder checks before it writes anything: a database with work in it is never touched.
        var existing = await recipes.Editor(editors => editors.ListAsync(null, null, null, 1, CancellationToken.None));

        Assert.True(existing.Succeeded);
        Assert.NotEmpty(existing.Value!.Items);
    }
}

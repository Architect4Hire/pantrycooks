using System.Text.Json;
using System.Text.Json.Serialization;
using Meilisearch;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Search.Domain.Gateways;
using PantryCooks.Search.Domain.Managers.Documents;
using PantryCooks.Search.Tests.Support;
using static PantryCooks.Search.Tests.Support.TestMessages;

namespace PantryCooks.Search.Tests.Relevance;

/// <summary>
/// The relevance fixtures (RP.1.13, SR-01): a small, versioned set of recipes, Catalog words and queries, run through
/// Search's own consumers and Worker into a <b>real</b> engine, and answered through its own facade. Typos and synonyms
/// are the engine's, so only the engine can be held to them; the fake index answers the rest of the tests. Version 2
/// adds a search's ingredients in and out (RP.1.15), whose filter the engine answers too, and version 3 the facets
/// (RP.1.16) — each recipe's time, difficulty, diet tags, allergen flags and terms, and the counts the engine gives.
/// </summary>
/// <remarks>
/// Skipped unless <c>PANTRYCOOKS_SEARCH_ENGINE</c> names a throwaway engine — its <c>recipes</c> index is deleted first:
/// <code>
/// docker run -d --rm --name pc-search-test -p 7799:7700 -e MEILI_MASTER_KEY=relevance-key getmeili/meilisearch:v1.60.1
/// $env:PANTRYCOOKS_SEARCH_ENGINE = "Endpoint=http://localhost:7799;MasterKey=relevance-key"
/// dotnet run --project src/Services/Search/PantryCooks.Search.Tests -- --filter-class "PantryCooks.Search.Tests.Relevance.*"
/// </code>
/// A change to the index's settings, the documents or the synonyms runs these before it is merged.
/// </remarks>
public sealed class RelevanceTests
{
    private const string EngineVariable = "PANTRYCOOKS_SEARCH_ENGINE";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static TheoryData<string> Queries()
    {
        var data = new TheoryData<string>();
        foreach (var query in Fixture.Load().Queries)
        {
            data.Add(query.Label);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Queries))]
    public async Task Each_query_finds_what_its_fixture_says(string label)
    {
        var engine = Environment.GetEnvironmentVariable(EngineVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(engine), $"{EngineVariable} is not set: no engine to hold to the fixtures.");

        var fixture = Fixture.Load();
        var query = fixture.Queries.Single(candidate => candidate.Label == label);
        var keys = await IndexedAsync(engine!, fixture);

        await using var search = keys.Host;
        var answer = await search.SearchAsync(
            query.Q,
            limit: 20,
            include: query.Ingredients?.Include,
            exclude: query.Ingredients?.Exclude,
            time: query.Facets?.Time,
            diet: query.Facets?.Diet,
            without: query.Facets?.Without,
            cuisine: query.Facets?.Cuisine,
            course: query.Facets?.Course,
            equipment: query.Facets?.Equipment,
            difficulty: query.Facets?.Difficulty);
        Assert.True(answer.Succeeded, answer.Error?.Code);
        var found = answer.Value!.Results.Select(result => keys.ById[result.Id]).ToList();
        var said = $"'{query.Label}' ({query.Why}) found [{string.Join(", ", found)}]";

        // The counts the engine gives, held to the fixture's own figures: "facet:value" to how many recipes it would
        // give (RP.1.16). Only the values the fixture names are checked, so a count it says nothing about is free.
        foreach (var (name, expected) in query.Counts ?? new Dictionary<string, int>(StringComparer.Ordinal))
        {
            var parts = name.Split(':', 2);
            var facet = Assert.Single(answer.Value.Facets, candidate => candidate.Facet == parts[0]);
            var value = Assert.Single(facet.Values, candidate => candidate.Value == parts[1]);
            Assert.Equal(expected, value.Count);
        }

        foreach (var name in query.NoValue ?? [])
        {
            var parts = name.Split(':', 2);
            var facet = Assert.Single(answer.Value.Facets, candidate => candidate.Facet == parts[0]);
            Assert.DoesNotContain(facet.Values, candidate => candidate.Value == parts[1]);
        }

        if (query.Exactly is { } exactly)
        {
            Assert.True(found.Order(StringComparer.Ordinal).SequenceEqual(exactly.Order(StringComparer.Ordinal)), said);
        }

        if (query.Top is { } top)
        {
            Assert.True(found.Take(top.Count).SequenceEqual(top), said);
        }

        if (query.TopAnyOf is { } any)
        {
            Assert.True(found.Count >= any.Count && found.Take(any.Count).All(any.Of.Contains), said);
        }

        foreach (var key in query.Includes ?? [])
        {
            Assert.True(found.Contains(key), said);
        }

        foreach (var key in query.Excludes ?? [])
        {
            Assert.False(found.Contains(key), said);
        }

        foreach (var pair in query.Before ?? [])
        {
            Assert.True(found.IndexOf(pair[0]) >= 0 && found.IndexOf(pair[0]) < found.IndexOf(pair[1]), said);
        }
    }

    private static async Task<(SearchHost Host, Dictionary<Guid, string> ById)> IndexedAsync(string engine, Fixture fixture)
    {
        var settings = engine.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Split('=', 2))
            .ToDictionary(part => part[0].Trim(), part => part[1].Trim(), StringComparer.OrdinalIgnoreCase);
        var client = new MeilisearchClient(settings["Endpoint"], settings["MasterKey"]);

        // A clean index every run: the fixtures are the whole of what it holds.
        var deleted = await client.DeleteIndexAsync(SearchIndexSchema.RecipesIndex);
        await client.WaitForTaskAsync(deleted.TaskUid);

        var search = await SearchHost.CreateAsync(provider => ActivatorUtilities.CreateInstance<MeilisearchIndexGateway>(provider, client));
        await search.Indexing(facade => facade.BootstrapAsync(CancellationToken.None));

        foreach (var ingredient in fixture.Ingredients)
        {
            await search.DeliverAsync(Ingredient(ingredient.Key, ingredient.Words, state: ingredient.State ?? IngredientStates.Active));
        }

        var terms = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var term in fixture.Terms)
        {
            var message = Term(term.Facet, term.Key, term.Name, state: term.State ?? TaxonomyTermStates.Active);
            terms[term.Key] = message.TermId;
            await search.DeliverAsync(message);
        }

        var ids = new Dictionary<Guid, string>();
        foreach (var recipe in fixture.Recipes)
        {
            // A recipe the fixture gives no diets or allergens is one whose producer carried none: nothing known, so it
            // answers no diet facet and is free of nothing (RP.1.16).
            var (diets, allergens) = recipe.Suitable is null && recipe.FreeOf is null
                ? (null, null)
                : Tags(recipe.Suitable ?? [], recipe.FreeOf ?? []);

            var message = Recipe(
                recipe.Title,
                slug: recipe.Key,
                lines: recipe.Lines,
                terms: [.. (recipe.Terms ?? []).Select(key => terms[key])],
                source: recipe.Source ?? "editorial",
                totalMinutes: recipe.TotalMinutes,
                difficulty: recipe.Difficulty,
                dietTags: diets,
                allergenTags: allergens);
            ids[message.RecipeId] = recipe.Key;
            await search.DeliverAsync(message);
        }

        await search.RunIndexingAsync();
        return (search, ids);
    }

    private sealed record Fixture(
        int Version,
        IReadOnlyList<FixtureIngredient> Ingredients,
        IReadOnlyList<FixtureTerm> Terms,
        IReadOnlyList<FixtureRecipe> Recipes,
        IReadOnlyList<FixtureQuery> Queries)
    {
        public static Fixture Load() => JsonSerializer.Deserialize<Fixture>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Relevance", "Fixtures", "relevance-v1.json")), Json)!;
    }

    private sealed record FixtureIngredient(string Key, IReadOnlyList<string> Words, string? State);

    private sealed record FixtureTerm(string Facet, string Key, string Name, string? State);

    private sealed record FixtureRecipe(
        string Key,
        string Title,
        IReadOnlyList<string> Lines,
        IReadOnlyList<string>? Terms,
        string? Source,
        int? TotalMinutes,
        string? Difficulty,
        /// <summary>The diets Recipes says it suits; null for a recipe whose producer carried no tags at all.</summary>
        IReadOnlyList<string>? Suitable,
        /// <summary>The allergens Recipes says it does not contain; null likewise.</summary>
        IReadOnlyList<string>? FreeOf);

    private sealed record FixtureQuery(
        string Q,
        FixtureIngredients? Ingredients,
        FixtureFacets? Facets,
        string Why,
        IReadOnlyList<string>? Exactly,
        IReadOnlyList<string>? Top,
        [property: JsonPropertyName("topAnyOf")] FixtureAnyOf? TopAnyOf,
        IReadOnlyList<string>? Includes,
        IReadOnlyList<string>? Excludes,
        IReadOnlyList<IReadOnlyList<string>>? Before,
        /// <summary>"facet:value" to the count the answer must carry for it (RP.1.16).</summary>
        IReadOnlyDictionary<string, int>? Counts,
        /// <summary>"facet:value" the answer must not offer at all — a retired term.</summary>
        IReadOnlyList<string>? NoValue)
    {
        /// <summary>What names the query among the theory's cases: its words, its ingredients and its facets.</summary>
        public string Label
        {
            get
            {
                var label = Ingredients is null
                    ? Q
                    : $"{Q} +[{string.Join(", ", Ingredients.Include ?? [])}] -[{string.Join(", ", Ingredients.Exclude ?? [])}]";

                return Facets is null ? label : $"{label} {Facets.Label}";
            }
        }
    }

    /// <summary>A query's facets (RP.1.16), as the request's own parameters.</summary>
    private sealed record FixtureFacets(
        string? Time,
        IReadOnlyList<string?>? Diet,
        IReadOnlyList<string?>? Without,
        string? Cuisine,
        string? Course,
        string? Equipment,
        string? Difficulty)
    {
        public string Label => "{" + string.Join(", ", new[]
        {
            Time is null ? null : $"time={Time}",
            Diet is null ? null : $"diet={string.Join('+', Diet)}",
            Without is null ? null : $"without={string.Join('+', Without)}",
            Cuisine is null ? null : $"cuisine={Cuisine}",
            Course is null ? null : $"course={Course}",
            Equipment is null ? null : $"equipment={Equipment}",
            Difficulty is null ? null : $"difficulty={Difficulty}",
        }.OfType<string>()) + "}";
    }

    /// <summary>A query's ingredients in and out (RP.1.15), as the request's <c>include</c> and <c>exclude</c>.</summary>
    private sealed record FixtureIngredients(IReadOnlyList<string?>? Include, IReadOnlyList<string?>? Exclude);

    private sealed record FixtureAnyOf(int Count, IReadOnlyList<string> Of);
}

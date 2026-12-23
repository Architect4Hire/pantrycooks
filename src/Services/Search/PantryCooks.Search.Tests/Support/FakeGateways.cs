using PantryCooks.Recipes.Contracts;
using PantryCooks.Search.Domain.Gateways;
using PantryCooks.Search.Domain.Managers.Documents;
using PantryCooks.Search.Domain.Managers.Projection;
using PantryCooks.Search.Domain.Managers.Querying;

namespace PantryCooks.Search.Tests.Support;

/// <summary>
/// The engine, in memory: what was written to it, and a plain word match to answer from. It does not pretend to rank
/// or forgive typos — that is the engine's, and <c>RelevanceTests</c> holds the real one to its fixtures.
/// </summary>
public sealed class FakeSearchIndex : ISearchIndexGateway
{
    private readonly Dictionary<string, IndexedRecipe> documents = new(StringComparer.Ordinal);

    internal IReadOnlyDictionary<string, IndexedRecipe> Documents => documents;

    /// <summary>Writes one document as the engine holds it, bypassing the builder: a document of an older shape.</summary>
    internal void Put(IndexedRecipe document) => documents[document.Id] = document;

    /// <summary>Empties the engine, as a lost volume would.</summary>
    public void Clear() => documents.Clear();

    public Dictionary<string, IEnumerable<string>> Synonyms { get; private set; } = new(StringComparer.Ordinal);

    public bool Unavailable { get; set; }

    public int EnsureCalls { get; private set; }

    internal List<IndexQuery> Queries { get; } = [];

    /// <summary>The estimate the engine answers with, when a test wants one other than the true count.</summary>
    public int? EstimateOverride { get; set; }

    public Task EnsureIndexAsync(CancellationToken cancellationToken)
    {
        EnsureCalls++;
        return Task.CompletedTask;
    }

    Task ISearchIndexGateway.UpsertAsync(IReadOnlyList<IndexedRecipe> written, CancellationToken cancellationToken)
    {
        foreach (var document in written)
        {
            documents[document.Id] = document;
        }

        return Task.CompletedTask;
    }

    Task ISearchIndexGateway.DeleteAsync(IReadOnlyList<Guid> recipeIds, CancellationToken cancellationToken)
    {
        foreach (var id in recipeIds)
        {
            documents.Remove(id.ToString("D", System.Globalization.CultureInfo.InvariantCulture));
        }

        return Task.CompletedTask;
    }

    public Task ReplaceSynonymsAsync(Dictionary<string, IEnumerable<string>> synonyms, CancellationToken cancellationToken)
    {
        Synonyms = synonyms;
        return Task.CompletedTask;
    }

    public Task<int> DocumentCountAsync(CancellationToken cancellationToken) => Task.FromResult(documents.Count);

    Task<IndexAnswer?> ISearchIndexGateway.SearchAsync(IndexQuery query, CancellationToken cancellationToken)
    {
        Queries.Add(query);
        if (Unavailable)
        {
            return Task.FromResult<IndexAnswer?>(null);
        }

        var matching = Matching(query, query.Facets).ToList();

        IEnumerable<IndexedRecipe> ordered = query.Sort switch
        {
            SearchSorts.Quickest => matching.OrderBy(document => document.TotalMinutes is null).ThenBy(document => document.TotalMinutes),
            SearchSorts.Newest => matching.OrderByDescending(document => document.PublishedAt),

            // Best rated first, then the most rated of equals, as the engine is asked (RP.3.7).
            SearchSorts.TopRated => matching
                .OrderByDescending(document => document.Rating)
                .ThenByDescending(document => document.RatingCount),
            _ => matching.OrderBy(document => document.Title, StringComparer.Ordinal),
        };

        var hits = ordered.Skip(query.Offset).Take(query.Limit)
            .Select(document => new IndexHit(document.Id, document.Slug, document.Title, document.Summary, document.Byline,
                document.Tested, document.TotalMinutes, document.Difficulty, document.Picture, document.Rating,
                document.RatingCount).ToResult())
            .ToList();

        // The facets' counts as the real gateway reads them (RP.1.16): a facet with a value chosen is counted with its
        // own choice dropped and every other filter in force, so the fake and the engine answer the same thing.
        var counts = new Dictionary<string, IReadOnlyDictionary<string, int>>(StringComparer.Ordinal);
        foreach (var facet in query.CountFacets)
        {
            var without = Matching(query, [.. query.Facets.Where(chosen => chosen.Facet != facet)]);
            var byValue = new Dictionary<string, int>(StringComparer.Ordinal);

            foreach (var document in without)
            {
                foreach (var value in ValuesOf(document, SearchFacets.FieldOf(facet), facet))
                {
                    byValue[value] = byValue.TryGetValue(value, out var count) ? count + 1 : 1;
                }
            }

            counts[facet] = byValue;
        }

        return Task.FromResult<IndexAnswer?>(new IndexAnswer(hits, EstimateOverride ?? matching.Count, counts));
    }

    /// <summary>Every document the words, the ingredients and <paramref name="facets"/> together match.</summary>
    private IEnumerable<IndexedRecipe> Matching(IndexQuery query, IReadOnlyList<FacetFilter> facets)
    {
        var words = query.Words.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        return documents.Values
            .Where(document => words.All(word =>
                new[] { document.Title, document.Summary ?? string.Empty, document.Byline }
                    .Concat(document.Ingredients).Concat(document.Tags)
                    .Any(text => text.Contains(word, StringComparison.OrdinalIgnoreCase)))
                && (query.Ingredients.Count == 0
                    || (document.IngredientPhrases is not null && query.Ingredients.All(filter => Satisfies(document, filter))))
                && facets.All(facet => Satisfies(document, facet)));
    }

    /// <summary>
    /// A facet is satisfied when the document carries one of its values — or every one of them, for the diets and the
    /// allergens, which stack. A document with nothing in the field satisfies nothing: every facet filters positively.
    /// </summary>
    private static bool Satisfies(IndexedRecipe document, FacetFilter facet)
    {
        var held = ValuesOf(document, facet.Field, facet.Facet, raw: true);
        return facet.All
            ? facet.Values.All(value => held.Contains(value, StringComparer.Ordinal))
            : facet.Values.Any(value => held.Contains(value, StringComparer.Ordinal));
    }

    /// <summary>
    /// The document's own values of one index field. With <paramref name="raw"/> they are in the index's form, as a
    /// filter names them; without, in the facet's own form, as a count is keyed by — a taxonomy term's prefix off.
    /// </summary>
    private static IReadOnlyList<string> ValuesOf(IndexedRecipe document, string field, string facet, bool raw = false)
    {
        IReadOnlyList<string> held = field switch
        {
            "timeBands" => document.TimeBands ?? [],
            "ratingBands" => document.RatingBands ?? [],
            "diets" => document.Diets ?? [],
            "freeOf" => document.FreeOf ?? [],
            "difficulty" => document.Difficulty is { } difficulty ? [difficulty] : [],
            _ => document.TermKeys ?? [],
        };

        if (raw || !SearchFacets.TaxonomyFacetOf.TryGetValue(facet, out var taxonomy))
        {
            return held;
        }

        var prefix = taxonomy + ":";
        return [.. held.Where(value => value.StartsWith(prefix, StringComparison.Ordinal)).Select(value => value[prefix.Length..])];
    }

    /// <summary>
    /// The engine's filter as <c>MeilisearchIndexGateway.FilterFor</c> writes it (RP.1.15): an include is satisfied by
    /// one of its ids or one of its phrases, and an exclude by neither. The relevance fixtures hold the engine to it.
    /// </summary>
    private static bool Satisfies(IndexedRecipe document, IngredientFilter filter)
    {
        var has = filter.IngredientIds.Any(document.IngredientIds.Contains)
            || filter.Phrases.Any(document.IngredientPhrases.Contains);
        return filter.Exclude ? !has : has;
    }
}

/// <summary>Recipes' internal read, in pages a test sets.</summary>
public sealed class FakeRecipesPublication : IRecipesPublicationGateway
{
    public List<IReadOnlyList<RecipeVersionPublishedV1>> Pages { get; } = [];

    public int Calls { get; private set; }

    /// <summary>The page index the next read fails on, once, as a Recipes that stopped answering would.</summary>
    public int? FailOnPage { get; set; }

    Task<(IReadOnlyList<RecipeUpdate> Recipes, Guid? NextAfter)> IRecipesPublicationGateway.ListPageAsync(
        Guid? after, CancellationToken cancellationToken)
    {
        Calls++;
        var index = after is null ? 0 : Pages.FindIndex(page => page.Count > 0 && page[^1].RecipeId == after) + 1;
        if (index == FailOnPage)
        {
            FailOnPage = null;
            throw new HttpRequestException("Recipes did not answer.");
        }

        if (index >= Pages.Count)
        {
            return Task.FromResult<(IReadOnlyList<RecipeUpdate>, Guid?)>(([], null));
        }

        var page = Pages[index];
        Guid? next = index + 1 < Pages.Count ? page[^1].RecipeId : null;
        return Task.FromResult<(IReadOnlyList<RecipeUpdate>, Guid?)>(([.. page.Select(RecipeUpdate.From)], next));
    }
}

/// <summary>Catalog's internal reads, from lists a test sets.</summary>
public sealed class FakeCatalogReference : ICatalogReferenceGateway
{
    public List<Catalog.Contracts.IngredientV1> Ingredients { get; } = [];

    public List<Catalog.Contracts.TaxonomyTermV1> Terms { get; } = [];

    Task<(IReadOnlyList<IngredientUpdate> Ingredients, string? NextAfter)> ICatalogReferenceGateway.ListIngredientsAsync(
        string? afterKey, CancellationToken cancellationToken) =>
        Task.FromResult<(IReadOnlyList<IngredientUpdate>, string?)>((
            afterKey is null
                ? [.. Ingredients.Select(ingredient => IngredientUpdate.From(ingredient.IngredientId, ingredient.Key, ingredient.State, ingredient.MergedIntoId, ingredient.Version, ingredient.Words))]
                : [],
            null));

    Task<IReadOnlyList<TermUpdate>> ICatalogReferenceGateway.ListTermsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TermUpdate>>(
            [.. Terms.Select(term => TermUpdate.From(term.TermId, term.Facet, term.Key, term.State, term.Version, term.Names, term.MergedIntoId, term.Landing))]);
}

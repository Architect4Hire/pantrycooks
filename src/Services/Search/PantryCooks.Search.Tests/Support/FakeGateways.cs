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

        var words = query.Words.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var matching = documents.Values
            .Where(document => words.All(word =>
                new[] { document.Title, document.Summary ?? string.Empty, document.Byline }
                    .Concat(document.Ingredients).Concat(document.Tags)
                    .Any(text => text.Contains(word, StringComparison.OrdinalIgnoreCase)))
                && (query.Ingredients.Count == 0
                    || (document.IngredientPhrases is not null && query.Ingredients.All(filter => Satisfies(document, filter)))))
            .ToList();

        IEnumerable<IndexedRecipe> ordered = query.Sort switch
        {
            SearchSorts.Quickest => matching.OrderBy(document => document.TotalMinutes is null).ThenBy(document => document.TotalMinutes),
            SearchSorts.Newest => matching.OrderByDescending(document => document.PublishedAt),
            _ => matching.OrderBy(document => document.Title, StringComparer.Ordinal),
        };

        var hits = ordered.Skip(query.Offset).Take(query.Limit)
            .Select(document => new IndexHit(document.Id, document.Slug, document.Title, document.Summary, document.Byline,
                document.Tested, document.TotalMinutes, document.Difficulty, document.Picture).ToResult())
            .ToList();

        return Task.FromResult<IndexAnswer?>(new IndexAnswer(hits, EstimateOverride ?? matching.Count));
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
            [.. Terms.Select(term => TermUpdate.From(term.TermId, term.Facet, term.Key, term.State, term.Version, term.Names))]);
}

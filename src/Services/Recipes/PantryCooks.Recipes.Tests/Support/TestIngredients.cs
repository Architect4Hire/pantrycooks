using System.Text.Json.Nodes;
using PantryCooks.BuildingBlocks.Text;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Recipes.Domain.Gateways.Catalog;
using PantryCooks.Recipes.Domain.Managers.Ingredients;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Domain.Managers.Tags;

namespace PantryCooks.Recipes.Tests.Support;

/// <summary>
/// Catalog's internal ingredient read, as the backfill sees it through its Gateway: the ingredients it answers, a page
/// at a time in key order, or the failure it answers with.
/// </summary>
public sealed class FakeCatalogIngredients : ICatalogIngredientGateway
{
    private readonly List<IngredientChangedV1> ingredients = [];

    /// <summary>How many a page holds: small, so a test sees the backfill follow the cursor.</summary>
    public int PageSize { get; set; } = 2;

    /// <summary>When set, the read throws it, as an unreachable Catalog does.</summary>
    public Exception? Failure { get; set; }

    public List<string?> PagesAskedFor { get; } = [];

    /// <summary>Catalog holds <paramref name="ingredient"/>, replacing any copy of it it held.</summary>
    public void Holds(IngredientChangedV1 ingredient)
    {
        ingredients.RemoveAll(held => held.IngredientId == ingredient.IngredientId);
        ingredients.Add(ingredient);
    }

    Task<(IReadOnlyList<IngredientUpdate> Ingredients, string? NextAfter)> ICatalogIngredientGateway.ListPageAsync(
        string? afterKey, CancellationToken cancellationToken)
    {
        PagesAskedFor.Add(afterKey);
        if (Failure is { } failure)
        {
            throw failure;
        }

        var ordered = ingredients
            .OrderBy(ingredient => ingredient.Key, StringComparer.Ordinal)
            .Where(ingredient => afterKey is null || string.CompareOrdinal(ingredient.Key, afterKey) > 0)
            .ToList();
        var page = ordered.Take(PageSize).ToList();

        return Task.FromResult<(IReadOnlyList<IngredientUpdate>, string?)>((
            [.. page.Select(IngredientUpdates.From)],
            ordered.Count > PageSize ? page[^1].Key : null));
    }
}

/// <summary>Canonical ingredients as Catalog would publish them.</summary>
public static class TestIngredients
{
    /// <summary>
    /// One ingredient at <paramref name="version"/>, with its words as Catalog derives them: each name and synonym and
    /// their plurals, in matching form, the stronger kind kept when two share a form.
    /// </summary>
    public static IngredientChangedV1 Ingredient(
        string key,
        string singular,
        string? plural = null,
        IReadOnlyList<string>? synonyms = null,
        string state = IngredientStates.Active,
        int version = 1,
        Guid? id = null,
        Guid? mergedInto = null,
        IReadOnlyDictionary<string, string>? allergens = null,
        IReadOnlyDictionary<string, string>? diets = null) =>
        new(
            id ?? Guid.CreateVersion7(),
            key,
            state,
            mergedInto,
            version,
            [new IngredientNameV1(Locale, singular, plural)],
            state == IngredientStates.Merged ? [] : Words(singular, plural, synonyms ?? []),
            allergens is null && diets is null ? null : [.. (allergens ?? new Dictionary<string, string>()).Select(pair => new IngredientAllergenV1(pair.Key, pair.Value))],
            allergens is null && diets is null ? null : [.. (diets ?? new Dictionary<string, string>()).Select(pair => new IngredientDietV1(pair.Key, pair.Value))]);

    /// <summary>
    /// A whole plant food reviewed against all nine allergens and the three diets: contains none, suits all — or, for
    /// each allergen in <paramref name="contains"/>, contains it, and for each diet in <paramref name="unsuitable"/>, does
    /// not suit it.
    /// </summary>
    public static IngredientChangedV1 Reviewed(
        string key, string singular, string? plural = null, IReadOnlyList<string>? contains = null, IReadOnlyList<string>? unsuitable = null,
        Guid? id = null, int version = 1) =>
        Ingredient(
            key,
            singular,
            plural,
            id: id,
            version: version,
            allergens: IngredientFacts.Allergens.ToDictionary(
                allergen => allergen, allergen => (contains ?? []).Contains(allergen) ? IngredientFacts.Contains : IngredientFacts.DoesNotContain),
            diets: IngredientFacts.Diets.ToDictionary(
                diet => diet, diet => (unsuitable ?? []).Contains(diet) ? IngredientFacts.NotSuitable : IngredientFacts.Suitable));

    public const string Locale = "en-US";

    /// <summary>A few ingredients a recipe's lines can name, enough for the save path's tests.</summary>
    public static IReadOnlyList<IngredientChangedV1> Starter { get; } =
    [
        Ingredient("onion", "onion", "onions", ["yellow onion"]),
        Ingredient("red-onion", "red onion", "red onions"),
        Ingredient("garlic", "garlic", synonyms: ["garlic clove"]),
        Ingredient("olive-oil", "olive oil", synonyms: ["extra virgin olive oil"]),
        Ingredient("salt", "salt"),
        Ingredient("black-pepper", "black pepper", synonyms: ["ground black pepper"]),
        Ingredient("chicken-breast", "chicken breast", "chicken breasts", ["boneless skinless chicken breast"]),
        Ingredient("all-purpose-flour", "all-purpose flour", synonyms: ["flour"]),
        Ingredient("egg", "egg", "eggs"),
        Ingredient("tomato", "tomato", "tomatoes"),
        Ingredient("diced-tomatoes", "canned diced tomatoes", synonyms: ["diced tomatoes", "canned tomatoes"]),
        Ingredient("butter", "butter"),
        Ingredient("half-and-half", "half-and-half", synonyms: ["half and half"]),
    ];

    /// <summary>The words of an ingredient, as Catalog's <c>IngredientDraft.LookupKeysFor</c> derives them.</summary>
    public static IReadOnlyList<IngredientWordV1> Words(string singular, string? plural, IReadOnlyList<string> synonyms)
    {
        var candidates = new List<IngredientWordV1>();

        void Add(string? text, string kind)
        {
            if (!string.IsNullOrWhiteSpace(text) && MatchingForm.Normalize(text) is { Length: > 0 } form)
            {
                candidates.Add(new IngredientWordV1(Locale, form, kind));
            }
        }

        Add(singular, IngredientWordKinds.Name);
        Add(plural, IngredientWordKinds.NamePlural);
        foreach (var synonym in synonyms)
        {
            Add(synonym, IngredientWordKinds.Synonym);
        }

        return [.. candidates.GroupBy(word => word.Form, StringComparer.Ordinal).Select(group => group.First())];
    }
}

/// <summary>
/// PantryCooks' real starter catalogue (RP.0.9, PC-56), read from Catalog's embedded file in the source tree, as the
/// parser's word index: what the ingredient line fixture is measured against.
/// </summary>
public sealed class StarterCatalogue
{
    private StarterCatalogue(
        IReadOnlyDictionary<string, IReadOnlyList<WordHit>> hits,
        IReadOnlyDictionary<Guid, string> keys,
        IReadOnlyDictionary<Guid, IngredientMeasureFacts> measures)
    {
        Hits = hits;
        Keys = keys;
        Measures = measures;
    }

    /// <summary>
    /// Each ingredient's density and measure answer (RP.2.2), as Catalog publishes them from its starter catalogue and
    /// its starter measure review, by the id it was given here.
    /// </summary>
    internal IReadOnlyDictionary<Guid, IngredientMeasureFacts> Measures { get; }

    /// <summary>Every word form of every ingredient, and what it means.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<WordHit>> Hits { get; }

    /// <summary>Each ingredient's key by the id it was given here.</summary>
    public IReadOnlyDictionary<Guid, string> Keys { get; }

    public static StarterCatalogue Load()
    {
        var document = JsonNode.Parse(SourceTree.Read(
            "src/Services/Catalog/PantryCooks.Catalog.Domain/Managers/Starter/starter-catalogue.json"))!;

        var answers = JsonNode.Parse(SourceTree.Read(
                "src/Services/Catalog/PantryCooks.Catalog.Domain/Managers/Starter/starter-measures.json"))!["ingredients"]!.AsArray()
            .ToDictionary(entry => entry!["key"]!.GetValue<string>(), entry => entry!["measure"]!.GetValue<string>(), StringComparer.Ordinal);

        var hits = new Dictionary<string, List<WordHit>>(StringComparer.Ordinal);
        var keys = new Dictionary<Guid, string>();
        var measures = new Dictionary<Guid, IngredientMeasureFacts>();

        foreach (var entry in document["ingredients"]!.AsArray())
        {
            var id = Guid.CreateVersion7();
            keys[id] = entry!["key"]!.GetValue<string>();
            measures[id] = new IngredientMeasureFacts(
                entry["density"] is JsonObject density
                    ? new DensityFact(density["grams"]!.GetValue<decimal>(), density["amount"]!.GetValue<decimal>(), density["unit"]!.GetValue<string>())
                    : null,
                answers.GetValueOrDefault(keys[id]));

            var name = entry["names"]!.AsArray()[0]!;
            var synonyms = (entry["synonyms"]?.AsArray() ?? [])
                .SelectMany(synonym => new[] { synonym!["singular"]!.GetValue<string>(), synonym["plural"]?.GetValue<string>() })
                .OfType<string>()
                .ToList();

            foreach (var word in TestIngredients.Words(
                name["singular"]!.GetValue<string>(), name["plural"]?.GetValue<string>(), synonyms))
            {
                if (!hits.TryGetValue(word.Form, out var list))
                {
                    hits[word.Form] = list = [];
                }

                list.Add(new WordHit(id, IngredientStates.Active));
            }
        }

        return new StarterCatalogue(
            hits.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<WordHit>)pair.Value, StringComparer.Ordinal),
            keys,
            measures);
    }
}

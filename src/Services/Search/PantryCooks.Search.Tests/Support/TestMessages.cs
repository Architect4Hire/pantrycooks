using PantryCooks.Catalog.Contracts;
using PantryCooks.Recipes.Contracts;

namespace PantryCooks.Search.Tests.Support;

/// <summary>The messages Search consumes, as their producers would write them.</summary>
public static class TestMessages
{
    public static readonly DateTimeOffset Published = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    public static RecipeVersionPublishedV1 Recipe(
        string title,
        Guid? id = null,
        long revision = 1,
        string? slug = null,
        IReadOnlyList<string>? lines = null,
        IReadOnlyList<Guid>? terms = null,
        string source = "editorial",
        int? totalMinutes = 30,
        bool tested = false,
        PublishedPictureV1? picture = null,
        DateTimeOffset? publishedAt = null,
        string? summary = null,
        IReadOnlyList<Guid?>? ingredientIds = null) => new(
            id ?? Guid.CreateVersion7(),
            revision,
            slug ?? Slug(title),
            title,
            summary,
            source,
            [.. (lines ?? []).Select((text, index) => new PublishedIngredientLineV1(text, ingredientIds is { } ids && index < ids.Count ? ids[index] : null))],
            terms ?? [],
            totalMinutes,
            "easy",
            tested,
            picture,
            publishedAt ?? Published,
            publishedAt ?? Published);

    public static string Slug(string title) =>
        string.Join('-', title.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));

    public static IngredientChangedV1 Ingredient(
        string key,
        IReadOnlyList<string> words,
        Guid? id = null,
        int version = 1,
        string state = IngredientStates.Active,
        Guid? mergedInto = null) => new(
            id ?? Guid.CreateVersion7(),
            key,
            state,
            mergedInto,
            version,
            words.Count == 0 ? [] : [new IngredientNameV1("en-US", words[0], null)],
            [.. words.Select((word, index) => new IngredientWordV1(
                "en-US", word, index == 0 ? IngredientWordKinds.Name : IngredientWordKinds.Synonym))]);

    public static TaxonomyTermChangedV1 Term(
        string facet, string key, string name, Guid? id = null, int version = 1, string state = TaxonomyTermStates.Active) =>
        new(id ?? Guid.CreateVersion7(), facet, key, state, version, [new TaxonomyTermNameV1("en-US", name)]);

    public static PublishedPictureV1 Picture(Guid? assetId = null) => new(
        assetId ?? Guid.CreateVersion7(),
        1600,
        1200,
        "A traybake on a wooden table.",
        [
            new PublishedRenditionV1(Guid.CreateVersion7(), "jpeg", "image/jpeg", 640, 480),
            new PublishedRenditionV1(Guid.CreateVersion7(), "avif", "image/avif", 1280, 960),
            new PublishedRenditionV1(Guid.CreateVersion7(), "jpeg", "image/jpeg", 320, 240),
            new PublishedRenditionV1(Guid.CreateVersion7(), "avif", "image/avif", 320, 240),
            new PublishedRenditionV1(Guid.CreateVersion7(), "webp", "image/webp", 320, 240),
        ]);
}

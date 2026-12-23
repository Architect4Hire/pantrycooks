using PantryCooks.Catalog.Contracts;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Search.Domain.Managers.Querying;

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
        IReadOnlyList<Guid?>? ingredientIds = null,
        string? difficulty = "easy",
        IReadOnlyList<PublishedRecipeTagV1>? dietTags = null,
        IReadOnlyList<PublishedRecipeTagV1>? allergenTags = null) => new(
            id ?? Guid.CreateVersion7(),
            revision,
            slug ?? Slug(title),
            title,
            summary,
            source,
            [.. (lines ?? []).Select((text, index) => new PublishedIngredientLineV1(text, ingredientIds is { } ids && index < ids.Count ? ids[index] : null))],
            terms ?? [],
            totalMinutes,
            difficulty,
            tested,
            picture,
            publishedAt ?? Published,
            publishedAt ?? Published,
            dietTags,
            allergenTags);

    /// <summary>
    /// A recipe's tags as Recipes computes them (RP.1.16): every diet and all nine allergens, always, each in its own
    /// state. <paramref name="suitable"/> names the diets it suits and <paramref name="freeOf"/> the allergens it is
    /// confirmed not to contain; everything else is not confirmed, which is what an unanswered tag reads as.
    /// </summary>
    public static (IReadOnlyList<PublishedRecipeTagV1> Diets, IReadOnlyList<PublishedRecipeTagV1> Allergens) Tags(
        IReadOnlyList<string>? suitable = null, IReadOnlyList<string>? freeOf = null)
    {
        const string notConfirmed = "not-confirmed";

        return (
            [.. SearchDietFacet.Keys.Select(key => new PublishedRecipeTagV1(
                key, suitable?.Contains(key, StringComparer.Ordinal) == true ? "suitable" : notConfirmed))],
            [.. SearchAllergenFacet.Keys.Select(key => new PublishedRecipeTagV1(
                key, freeOf?.Contains(key, StringComparer.Ordinal) == true ? "does-not-contain" : notConfirmed))]);
    }

    /// <summary>A recipe's rating figures, as Community says them (CM-03, RP.3.7).</summary>
    public static PantryCooks.Community.Contracts.RecipeRatingChangedV1 Rating(
        Guid recipeId,
        decimal? average,
        int ratingCount,
        int reviewCount = 0,
        long revision = 1) => new(recipeId, revision, average, ratingCount, reviewCount, Published);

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
        string facet,
        string key,
        string name,
        Guid? id = null,
        int version = 1,
        string state = TaxonomyTermStates.Active,
        Guid? mergedIntoId = null,
        string? lede = null,
        IReadOnlyList<string>? paragraphs = null) =>
        new(
            id ?? Guid.CreateVersion7(),
            facet,
            key,
            state,
            version,
            [new TaxonomyTermNameV1("en-US", name, lede, paragraphs)],
            mergedIntoId);

    /// <summary>
    /// A snapshot of Recipes' view leaderboard (RP.1.17, PC-202), as the sweep that counts its own funnel writes it.
    /// </summary>
    public static RecipeViewsRankedV1 Views(
        IReadOnlyList<(Guid RecipeId, int Views)> counts,
        DateTimeOffset? computedAt = null,
        bool partial = false)
    {
        var at = computedAt ?? Published.AddDays(2);
        return new RecipeViewsRankedV1(
            at - TimeSpan.FromDays(7),
            at,
            at,
            partial,
            [.. counts.Select(count => new RecipeViewCountV1(count.RecipeId, count.Views))]);
    }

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

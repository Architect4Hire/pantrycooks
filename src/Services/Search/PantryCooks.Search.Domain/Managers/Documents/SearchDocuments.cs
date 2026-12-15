using System.Globalization;
using PantryCooks.Media.Contracts;
using PantryCooks.Search.Domain.Managers.Projection;
using PantryCooks.Search.Domain.Managers.Querying;

namespace PantryCooks.Search.Domain.Managers.Documents;

/// <summary>A recipe's copy and the taxonomy terms it names, read together to build its document.</summary>
internal sealed record DocumentSource(
    RecipeDocument Recipe,
    IReadOnlyList<DocumentLine> Lines,
    DocumentPicture? Picture,
    IReadOnlyList<SearchTerm> Terms,
    IReadOnlyList<DocumentTag> DietTags,
    IReadOnlyList<DocumentTag> AllergenTags,

    /// <summary>Its rating figures as Community says them, or null for a recipe nobody has rated (RP.3.7).</summary>
    RecipeRating? Rating = null);

/// <summary>
/// Builds the engine's document for a recipe (RP.1.13, PC-177). Pure: the same copy always builds the same document,
/// which is what makes indexing a recipe twice harmless.
/// </summary>
internal static class SearchDocuments
{
    /// <summary>The order a <c>&lt;picture&gt;</c> offers its sources in, as Recipes' page does: AVIF first, JPEG last.</summary>
    private static readonly string[] FormatOrder = ["avif", "webp", "jpeg"];

    public static IndexedRecipe Build(DocumentSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var recipe = source.Recipe;

        // A retired term is never shown to a visitor (PC-132), so it is never matched for one either; and a term Search
        // has not heard of yet is left out until it has.
        var terms = source.Terms
            .Where(term => term.State == Catalog.Contracts.TaxonomyTermStates.Active && !string.IsNullOrWhiteSpace(term.Name))
            .ToList();

        return new IndexedRecipe(
            recipe.RecipeId.ToString("D", CultureInfo.InvariantCulture),
            recipe.Slug,
            recipe.Title,
            recipe.Summary,
            [.. source.Lines.Select(line => line.Text)],
            [.. terms.Select(term => term.Name!)],
            Bylines.For(recipe.Source),
            recipe.Source,
            [.. source.Lines.Where(line => line.IngredientId is not null)
                .Select(line => line.IngredientId!.Value.ToString("D", CultureInfo.InvariantCulture))
                .Distinct(StringComparer.Ordinal)],
            IngredientTokens.PhrasesOf(source.Lines.Select(line => line.Text)),
            [.. terms.Select(term => $"{term.Facet}:{term.Key}")],
            [.. SearchTimeFacet.BandsOf(recipe.TotalMinutes)],

            // A diet only where Recipes says the tag in effect is suitable, an allergen only where it says the recipe
            // does not contain it (RP.1.16): nothing known is left out, so a not-confirmed recipe never answers a
            // diet and is never "free of" (PC-149).
            [.. source.DietTags.Where(tag => tag.State == SearchDietFacet.Suitable)
                .Select(tag => tag.Key)
                .Where(key => SearchDietFacet.Keys.Contains(key, StringComparer.Ordinal))
                .Distinct(StringComparer.Ordinal)],
            [.. source.AllergenTags.Where(tag => tag.State == SearchAllergenFacet.DoesNotContain)
                .Select(tag => tag.Key)
                .Where(key => SearchAllergenFacet.Keys.Contains(key, StringComparer.Ordinal))
                .Distinct(StringComparer.Ordinal)],
            recipe.TotalMinutes,
            recipe.Difficulty,
            recipe.Tested,
            recipe.PublishedAt.ToUnixTimeSeconds(),
            Picture(source.Picture),

            // The average as Community worked it out, never re-derived here; 0 for a recipe nobody has rated, which
            // is the figure the engine sorts last and the one a card draws no stars for (RP.3.7).
            (double)(source.Rating?.Average ?? 0m),
            source.Rating?.RatingCount ?? 0,
            [.. SearchRatingFacet.BandsOf(source.Rating?.Average)]);
    }

    private static IndexedPicture? Picture(DocumentPicture? picture) => picture is null
        ? null
        : new IndexedPicture(
            picture.AssetId,
            picture.Width,
            picture.Height,
            picture.AltText,
            [.. picture.Renditions
                .GroupBy(rendition => rendition.Format, StringComparer.Ordinal)
                .OrderBy(group => Rank(group.Key))
                .Select(group => group.OrderBy(rendition => rendition.Width).ToList())
                .Select(renditions => new IndexedPictureSource(
                    renditions[0].Format,
                    renditions[0].MediaType,
                    string.Join(", ", renditions.Select(rendition =>
                        $"{MediaRoutes.RenditionUrl(rendition.Id)} {rendition.Width.ToString(CultureInfo.InvariantCulture)}w")),
                    [.. renditions.Select(rendition => new IndexedRendition(
                        MediaRoutes.RenditionUrl(rendition.Id), rendition.Width, rendition.Height))]))]);

    private static int Rank(string format)
    {
        var index = Array.IndexOf(FormatOrder, format);
        return index < 0 ? FormatOrder.Length : index;
    }
}

/// <summary>
/// Who a recipe is from, in words, until bylines exist (RP.4.3): its source's label (PC-181). Indexed, so "pantrypress"
/// finds what PantryPress syndicated, and shown on the card. Never an account: Search holds none.
/// </summary>
internal static class Bylines
{
    public static string For(string source) => source switch
    {
        "editorial" => "PantryCooks editors",
        "community" => "PantryCooks community",
        "pantrypress" => "PantryPress",
        "creatorpantry" => "CreatorPantry",

        // A source Search has not been taught: said plainly rather than guessed at.
        _ => "PantryCooks",
    };
}

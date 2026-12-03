using System.Globalization;
using PantryCooks.Media.Contracts;
using PantryCooks.Recipes.Domain.Managers.Pictures;

namespace PantryCooks.Recipes.Domain.Managers.Recipes;

/// <summary>
/// A recipe as a caller is told about it. The <c>srcset</c> is written here, on the server: a page renders the
/// server's figures and computes none of its own (<c>.claude/rules/frontend.md</c>).
/// </summary>
internal static class RecipeMapping
{
    /// <summary>
    /// The order a <c>&lt;picture&gt;</c> offers its sources in — AVIF first, JPEG last — so each browser takes the
    /// best it reads. Named here rather than read from Media, which publishes a format's name and not its rank.
    /// </summary>
    private static readonly string[] FormatOrder = ["avif", "webp", "jpeg"];

    public static RecipeServiceModel ToPublicModel(RecipeRecord recipe, string? redirectedFromSlug) => new(
        recipe.Id,
        recipe.Slug,
        redirectedFromSlug,
        recipe.Title,
        recipe.Summary,
        ToPicture(recipe.HeroPicture),
        [.. recipe.Gallery.Select(picture => ToPicture(picture)!)],
        recipe.PublishedAt,
        recipe.UpdatedAt);

    public static AdminRecipeSummaryServiceModel ToSummaryModel(RecipeSummaryRecord recipe) => new(
        recipe.Id, recipe.Slug, recipe.Title, recipe.Status, recipe.HasHeroPicture, recipe.UpdatedAt);

    public static AdminRecipeServiceModel ToAdminModel(RecipeRecord recipe) => new(
        recipe.Id,
        recipe.Slug,
        recipe.RetiredSlugs,
        recipe.Title,
        recipe.Summary,
        recipe.Status,
        recipe.Version,
        ToPicture(recipe.HeroPicture),
        [.. recipe.Gallery.Select(picture => ToPicture(picture)!)],
        recipe.CreatedAt,
        recipe.UpdatedAt,
        recipe.PublishedAt);

    private static RecipePictureServiceModel? ToPicture(PictureRecord? picture) => picture is null
        ? null
        : new RecipePictureServiceModel(
            picture.AssetId,
            picture.Width,
            picture.Height,
            picture.AltText,
            picture.RightsHolder,
            picture.Attribution,
            Sources(picture.Renditions));

    /// <summary>
    /// One source per format, in <see cref="FormatOrder"/>. A format with no renditions is left out rather than
    /// offered empty, and a format Media adds later that this list does not rank goes last, in its own source,
    /// rather than being dropped.
    /// </summary>
    private static IReadOnlyList<RecipeSourceServiceModel> Sources(IReadOnlyList<RenditionRecord> renditions)
    {
        var sources = new List<RecipeSourceServiceModel>();

        var formats = renditions
            .Select(rendition => rendition.Format)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(format => Array.IndexOf(FormatOrder, format) is var rank && rank >= 0 ? rank : FormatOrder.Length)
            .ThenBy(format => format, StringComparer.Ordinal);

        foreach (var format in formats)
        {
            var ofFormat = renditions
                .Where(rendition => rendition.Format == format)
                .OrderBy(rendition => rendition.Width)
                .Select(rendition => new RecipeRenditionServiceModel(
                    rendition.Id, MediaRoutes.RenditionUrl(rendition.Id), rendition.Width, rendition.Height, rendition.ByteSize))
                .ToList();

            // Each URL with its width descriptor, narrowest first: the attribute value a page writes verbatim.
            var srcset = string.Join(
                ", ",
                ofFormat.Select(rendition => $"{rendition.Url} {rendition.Width.ToString(CultureInfo.InvariantCulture)}w"));

            sources.Add(new RecipeSourceServiceModel(format, MediaTypeOf(renditions, format), srcset, ofFormat));
        }

        return sources;
    }

    /// <summary>The media type Media published for that format, which is what the <c>&lt;source&gt;</c> declares.</summary>
    private static string MediaTypeOf(IReadOnlyList<RenditionRecord> renditions, string format) =>
        renditions.First(rendition => rendition.Format == format).MediaType;
}

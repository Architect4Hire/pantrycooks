using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Domain.Managers.Pictures;

namespace PantryCooks.Recipes.Domain.Managers.Recipes;

/// <summary>
/// A published recipe as <see cref="RecipeVersionPublishedV1"/> carries it (RP.1.13, PC-178): the same facts its
/// public read shows, from the same record, so the event can never say more than the page does.
/// </summary>
internal static class RecipePublication
{
    /// <summary>The event for <paramref name="recipe"/>, at <paramref name="revision"/>.</summary>
    /// <remarks>
    /// Only a published recipe from a public source reaches here: the record comes from the published read, which
    /// filters both (<c>FindPublishedByIdAsync</c>). Checked again, because an imported or AI-adapted recipe in a
    /// search index is a privacy defect, not a ranking one (RC-10, PC-136).
    /// </remarks>
    public static RecipeVersionPublishedV1 ToEvent(RecipeRecord recipe, long revision)
    {
        ArgumentNullException.ThrowIfNull(recipe);

        if (recipe.Status != RecipeStatuses.Published
            || !RecipeSources.Publishable.Contains(recipe.Source, StringComparer.Ordinal)
            || recipe.PublishedAt is not { } publishedAt)
        {
            throw new InvalidOperationException("Only a published recipe from a public source is ever published as an event.");
        }

        return new RecipeVersionPublishedV1(
            recipe.Id,
            revision,
            recipe.Slug,
            recipe.Title,
            recipe.Summary,
            recipe.Source,
            [.. recipe.Lines.Select(line => new PublishedIngredientLineV1(line.Text, TrustedIngredient(line)))],
            [.. recipe.Terms.OrderBy(term => term.Facet, StringComparer.Ordinal).ThenBy(term => term.Position).Select(term => term.TermId)],
            RecipeFactRules.TotalMinutes(recipe.Facts.PrepMinutes, recipe.Facts.CookMinutes, recipe.Facts.RestMinutes),
            recipe.Facts.Difficulty,
            recipe.TestedAt is not null,
            ToPicture(recipe.HeroPicture),
            publishedAt,
            recipe.UpdatedAt);
    }

    /// <summary>The canonical ingredient a line's parse names, when that parse is trusted (PC-145); never a guess.</summary>
    private static Guid? TrustedIngredient(RecipeIngredientLineRecord line) =>
        line.Parse is { } parse && ParseStatuses.IsTrusted(parse.Parse.Status) ? parse.Ingredient?.Id : null;

    private static PublishedPictureV1? ToPicture(PictureRecord? picture) => picture is null
        ? null
        : new PublishedPictureV1(
            picture.AssetId,
            picture.Width,
            picture.Height,
            picture.AltText,
            [.. picture.Renditions
                .OrderBy(rendition => rendition.Format, StringComparer.Ordinal)
                .ThenBy(rendition => rendition.Width)
                .Select(rendition => new PublishedRenditionV1(
                    rendition.Id, rendition.Format, rendition.MediaType, rendition.Width, rendition.Height))]);
}

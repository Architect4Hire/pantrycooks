using PantryCooks.Recipes.Domain.Managers.Pictures;

namespace PantryCooks.Recipes.Domain.Managers.Recipes;

/// <summary>
/// A recipe's title, slug, summary and pictures as Business has checked them: everything a write needs, with the
/// slug already normalised and every picture already known to be ready.
/// </summary>
/// <param name="Title">The title, trimmed.</param>
/// <param name="Slug">The slug, well formed, or null to leave the recipe's own alone (a save that is not a rename).</param>
/// <param name="Summary">The summary, trimmed, or null.</param>
/// <param name="HeroPictureAssetId">A ready recipe photograph, or null.</param>
/// <param name="GalleryAssetIds">Ready recipe photographs in order, each named once.</param>
/// <param name="IngredientGroups">Its ingredient groups in order, never empty (RC-03).</param>
/// <param name="StepGroups">Its step groups in order, never empty.</param>
internal sealed record RecipeContent(
    string Title,
    string? Slug,
    string? Summary,
    Guid? HeroPictureAssetId,
    IReadOnlyList<Guid> GalleryAssetIds,
    IReadOnlyList<RecipeGroupDraft> IngredientGroups,
    IReadOnlyList<RecipeGroupDraft> StepGroups);

/// <summary>
/// One group as Business has checked it: the group it is, or null for one to be created, and the name to write.
/// Its position is where it sits in the list that holds it.
/// </summary>
/// <param name="Id">The group this keeps, or null to add one.</param>
/// <param name="Name">The heading, trimmed, or null for an unnamed group.</param>
internal sealed record RecipeGroupDraft(Guid? Id, string? Name);

/// <summary>One group as a repository reads it, in position order.</summary>
/// <param name="Id">The group, stable for its life.</param>
/// <param name="Name">The name an editor typed, or null.</param>
internal sealed record RecipeGroupRecord(Guid Id, string? Name);

/// <summary>Which recipe a slug names, and whether it is the one the recipe is read by now.</summary>
/// <param name="RecipeId">The recipe.</param>
/// <param name="IsCurrent">False for a retired slug, which the read answers with a redirect.</param>
internal sealed record SlugOwner(Guid RecipeId, bool IsCurrent);

/// <summary>One recipe in the editors' list, as a repository reads it.</summary>
/// <param name="Id">The recipe.</param>
/// <param name="Slug">Its current slug, which is also the list's cursor.</param>
/// <param name="Title">The title.</param>
/// <param name="Status">One of <see cref="RecipeStatuses"/>.</param>
/// <param name="HasHeroPicture">Whether it has a hero picture at all; the list does not draw it.</param>
/// <param name="UpdatedAt">When it last changed.</param>
internal sealed record RecipeSummaryRecord(
    Guid Id, string Slug, string Title, string Status, bool HasHeroPicture, DateTimeOffset UpdatedAt);

/// <summary>One recipe with its pictures, as a repository reads it.</summary>
/// <param name="Id">The recipe.</param>
/// <param name="Slug">Its current slug.</param>
/// <param name="RetiredSlugs">Every slug it has had before, newest first.</param>
/// <param name="Title">The title.</param>
/// <param name="Summary">The summary, or null.</param>
/// <param name="Status">One of <see cref="RecipeStatuses"/>.</param>
/// <param name="Version">The concurrency token.</param>
/// <param name="HeroPicture">The hero picture's projected facts, or null when it has none or Media has not finished it.</param>
/// <param name="Gallery">The gallery's projected facts, in position order.</param>
/// <param name="IngredientGroups">Its ingredient groups, in position order; never empty.</param>
/// <param name="StepGroups">Its step groups, in position order; never empty.</param>
/// <param name="CreatedAt">When it was created.</param>
/// <param name="UpdatedAt">When it last changed.</param>
/// <param name="PublishedAt">When it first became public, or null.</param>
internal sealed record RecipeRecord(
    Guid Id,
    string Slug,
    IReadOnlyList<string> RetiredSlugs,
    string Title,
    string? Summary,
    string Status,
    int Version,
    PictureRecord? HeroPicture,
    IReadOnlyList<PictureRecord> Gallery,
    IReadOnlyList<RecipeGroupRecord> IngredientGroups,
    IReadOnlyList<RecipeGroupRecord> StepGroups,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? PublishedAt);

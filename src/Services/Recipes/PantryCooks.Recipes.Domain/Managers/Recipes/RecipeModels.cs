using PantryCooks.BuildingBlocks.Problems;

namespace PantryCooks.Recipes.Domain.Managers.Recipes;

/// <summary>
/// One group of a recipe's ingredients or of its method, as an editor sends it (RC-03). Its position is where it
/// sits in the list it arrives in, so reordering is sending the same groups in a different order.
/// </summary>
/// <param name="Id">
/// The group to keep, which keeps everything in it, or null to add one. A group the recipe has and the request does
/// not name is deleted with its contents; on a create there is nothing to identify, so an id is refused.
/// </param>
/// <param name="Name">
/// The heading — "For the sauce" — or null for an unnamed group. Blank is unnamed. A recipe may leave one group
/// unnamed and no more, and two groups may not share a name.
/// </param>
public sealed record RecipeGroupViewModel(Guid? Id = null, string? Name = null);

/// <summary>
/// A new recipe, as an editor sends it (<c>POST /api/v1/admin/recipes</c>). A recipe is created as a draft: nothing
/// is public until someone publishes it.
/// </summary>
/// <param name="Title">The title, as they wrote it.</param>
/// <param name="Slug">
/// The slug to read it by, or null to take one from the title. Chosen once and then only changed by a rename, which
/// keeps the old one as a redirect.
/// </param>
/// <param name="Summary">The sentence or two under the title, or null.</param>
/// <param name="HeroPictureAssetId">A Media asset id, or null. It must be a picture Media has made ready.</param>
/// <param name="GalleryAssetIds">Media asset ids in the order they should appear, or null for no gallery.</param>
/// <param name="IngredientGroups">
/// The ingredient groups, in order, or null for one unnamed group. A recipe always has at least one group, so a
/// recipe created without any is created with one and nothing in the schema has to cope with none (RC-03).
/// </param>
/// <param name="StepGroups">The step groups, in order, or null for one unnamed group.</param>
public sealed record CreateRecipeViewModel(
    string? Title = null,
    string? Slug = null,
    string? Summary = null,
    Guid? HeroPictureAssetId = null,
    IReadOnlyList<Guid>? GalleryAssetIds = null,
    IReadOnlyList<RecipeGroupViewModel?>? IngredientGroups = null,
    IReadOnlyList<RecipeGroupViewModel?>? StepGroups = null);

/// <summary>
/// A recipe as an editor saves it (<c>PUT /api/v1/admin/recipes/{recipeId}</c>), from the version it was read at.
/// </summary>
/// <remarks>
/// A <paramref name="Slug"/> different from the recipe's current one is a rename: the old slug is retired and keeps
/// redirecting to the recipe for good (RC-01). A null slug leaves it alone — a rename is always deliberate, and
/// never a side effect of retitling.
/// </remarks>
/// <param name="Title">The title.</param>
/// <param name="Slug">The slug to read it by from now on, or null to keep the current one.</param>
/// <param name="Summary">The summary, or null to clear it.</param>
/// <param name="HeroPictureAssetId">A ready Media asset id, or null to show no hero picture.</param>
/// <param name="GalleryAssetIds">The gallery, in order. Null and empty both clear it.</param>
/// <param name="IngredientGroups">
/// The ingredient groups, in order. A group named by its id is kept, with everything in it; one named without an id
/// is added; one the recipe has and this list does not name is deleted with its contents. Null and empty both leave
/// the recipe with one unnamed group — the one it already had, so a save that says nothing about grouping does not
/// throw away the lines in it.
/// </param>
/// <param name="StepGroups">The step groups, in order, by the same rules.</param>
/// <param name="Version">The version the editor read, so a save from an older one is refused.</param>
/// <remarks>
/// This is a <c>PUT</c>, so it replaces: an omitted field is a field set to nothing, and the summary, the hero
/// picture and the gallery are all cleared by omitting them. <paramref name="Slug"/> is the one exception, and it
/// is deliberate — a rename is irreversible in the sense that matters (the old slug is never freed again), so it
/// happens only when it is asked for by name.
/// </remarks>
public sealed record SaveRecipeViewModel(
    int Version,
    string? Title = null,
    string? Slug = null,
    string? Summary = null,
    Guid? HeroPictureAssetId = null,
    IReadOnlyList<Guid>? GalleryAssetIds = null,
    IReadOnlyList<RecipeGroupViewModel?>? IngredientGroups = null,
    IReadOnlyList<RecipeGroupViewModel?>? StepGroups = null);

/// <summary>What publishing a recipe takes: the version the editor read, so two editors cannot both publish.</summary>
/// <param name="Version">The version the recipe was read at.</param>
public sealed record PublishRecipeViewModel(int Version);

/// <summary>One rendition a page may ask Media for.</summary>
/// <param name="Id">Its id, which its URL is built from.</param>
/// <param name="Url">Where to fetch it, relative to whoever served the page.</param>
/// <param name="Width">Its width in pixels: the <c>srcset</c> width descriptor.</param>
/// <param name="Height">Its height, so the page reserves the space before the bytes arrive.</param>
/// <param name="ByteSize">How large it is.</param>
public sealed record RecipeRenditionServiceModel(Guid Id, string Url, int Width, int Height, long ByteSize);

/// <summary>
/// Every rendition of one format, with the <c>srcset</c> attribute value a page writes verbatim. The browser does
/// no arithmetic: the widths, the heights and the string are all the server's
/// (<c>.claude/rules/frontend.md</c>).
/// </summary>
/// <param name="Format">One of <c>avif</c>, <c>webp</c>, <c>jpeg</c>.</param>
/// <param name="MediaType">The <c>type</c> of the <c>&lt;source&gt;</c>.</param>
/// <param name="Srcset">The attribute value: each URL and its width descriptor, narrowest first.</param>
/// <param name="Renditions">The same set, structured, for a client that composes its own markup.</param>
public sealed record RecipeSourceServiceModel(
    string Format, string MediaType, string Srcset, IReadOnlyList<RecipeRenditionServiceModel> Renditions);

/// <summary>
/// One picture on a recipe, as a page draws it: the asset it is, its intrinsic size, the words beside it, and every
/// rendition grouped by format.
/// </summary>
/// <param name="AssetId">Media's asset id.</param>
/// <param name="Width">The intrinsic width a page lays out against.</param>
/// <param name="Height">The intrinsic height.</param>
/// <param name="AltText">
/// What is visible in it, in the uploader's own words, or null. Never written from the recipe's title: nothing here
/// has looked at the pixels (<c>.claude/rules/media.md</c>).
/// </param>
/// <param name="RightsHolder">Who holds the copyright, or null.</param>
/// <param name="Attribution">The credit line to show beside it, or null.</param>
/// <param name="Sources">
/// The renditions, grouped by format, widest browser support last, so a <c>&lt;picture&gt;</c> is written in order.
/// </param>
public sealed record RecipePictureServiceModel(
    Guid AssetId,
    int Width,
    int Height,
    string? AltText,
    string? RightsHolder,
    string? Attribution,
    IReadOnlyList<RecipeSourceServiceModel> Sources);

/// <summary>
/// One group of a recipe's ingredients or of its method, as a page draws it (RC-03).
/// </summary>
/// <param name="Id">The group, which its lines and steps belong to.</param>
/// <param name="Heading">
/// The heading to draw, or null when there is none to draw. A heading separates, so a recipe with a single group
/// has nothing to separate from and this is null even when the group has a name — the name is kept, and comes back
/// the moment a second group makes a heading worth drawing. The server decides this, not the page
/// (<c>.claude/rules/frontend.md</c>: the browser renders the server's figures).
/// </param>
public sealed record RecipeGroupServiceModel(Guid Id, string? Heading);

/// <summary>
/// A recipe as a public page is served it (<c>GET /api/v1/recipes/{slug}</c>). Only a published recipe is ever
/// answered, so nothing here needs a state a visitor has to interpret.
/// </summary>
/// <param name="Id">The recipe.</param>
/// <param name="Slug">Its canonical slug: the one its page's canonical URL is built from.</param>
/// <param name="RedirectedFromSlug">
/// The retired slug the caller asked for, when it was not the canonical one, and otherwise null. A page that gets a
/// value here answers the browser with a 301 to the canonical path (RC-01, <c>.claude/rules/seo-ssr.md</c>).
/// </param>
/// <param name="Title">The title, as its author wrote it.</param>
/// <param name="Summary">The sentence or two under the title, or null.</param>
/// <param name="HeroPicture">The picture at the top of the page, or null.</param>
/// <param name="Gallery">The rest of its pictures, in order; empty when it has none.</param>
/// <param name="IngredientGroups">
/// Its ingredient groups, in the author's order; never empty. The lines in them arrive with RP.1.8 (RC-02).
/// </param>
/// <param name="StepGroups">Its step groups, in order; never empty. The steps arrive with RP.1.4 (RC-04).</param>
/// <remarks>
/// There is no <c>video</c> field. The column exists (<c>Recipe.VideoAssetId</c>) so the prompt that brings video
/// adds behaviour rather than a schema change, but Media cannot hold a video until ED-03 (RP.10.17) and an optional
/// field added then is a compatible change (<c>.claude/rules/api-contract.md</c>, "Compatibility") — whereas a
/// field shipped now, typed as a picture, would freeze the wrong shape into the contract.
/// </remarks>
/// <param name="PublishedAt">When it first became public.</param>
/// <param name="UpdatedAt">When it last changed.</param>
public sealed record RecipeServiceModel(
    Guid Id,
    string Slug,
    string? RedirectedFromSlug,
    string Title,
    string? Summary,
    RecipePictureServiceModel? HeroPicture,
    IReadOnlyList<RecipePictureServiceModel> Gallery,
    IReadOnlyList<RecipeGroupServiceModel> IngredientGroups,
    IReadOnlyList<RecipeGroupServiceModel> StepGroups,
    DateTimeOffset? PublishedAt,
    DateTimeOffset UpdatedAt);

/// <summary>
/// One group as its editors see it: the name as it was typed, whether or not a page would draw it.
/// </summary>
/// <param name="Id">The group, to name on the next save to keep it and everything in it.</param>
/// <param name="Name">The name an editor typed, or null for an unnamed group.</param>
public sealed record AdminRecipeGroupServiceModel(Guid Id, string? Name);

/// <summary>
/// A recipe as its editors see it: in any state, with the version to name on the next change, and the pictures it
/// holds whether or not Media has finished them.
/// </summary>
/// <param name="Id">The recipe.</param>
/// <param name="Slug">Its current slug.</param>
/// <param name="RetiredSlugs">Every slug it has had before, newest first; each still redirects to it.</param>
/// <param name="Title">The title.</param>
/// <param name="Summary">The summary, or null.</param>
/// <param name="Status">One of <see cref="RecipeStatuses"/>.</param>
/// <param name="Version">The version to name on the next save.</param>
/// <param name="HeroPicture">The hero picture, or null.</param>
/// <param name="Gallery">The gallery, in order.</param>
/// <param name="IngredientGroups">Its ingredient groups, in order; never empty.</param>
/// <param name="StepGroups">Its step groups, in order; never empty.</param>
/// <param name="CreatedAt">When it was created.</param>
/// <param name="UpdatedAt">When it last changed.</param>
/// <param name="PublishedAt">When it first became public, or null.</param>
public sealed record AdminRecipeServiceModel(
    Guid Id,
    string Slug,
    IReadOnlyList<string> RetiredSlugs,
    string Title,
    string? Summary,
    string Status,
    int Version,
    RecipePictureServiceModel? HeroPicture,
    IReadOnlyList<RecipePictureServiceModel> Gallery,
    IReadOnlyList<AdminRecipeGroupServiceModel> IngredientGroups,
    IReadOnlyList<AdminRecipeGroupServiceModel> StepGroups,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? PublishedAt);

/// <summary>One recipe in the editors' list.</summary>
/// <param name="Id">The recipe.</param>
/// <param name="Slug">Its current slug.</param>
/// <param name="Title">The title.</param>
/// <param name="Status">One of <see cref="RecipeStatuses"/>.</param>
/// <param name="HasHeroPicture">Whether it has a hero picture at all; the list does not draw it.</param>
/// <param name="UpdatedAt">When it last changed.</param>
public sealed record AdminRecipeSummaryServiceModel(
    Guid Id, string Slug, string Title, string Status, bool HasHeroPicture, DateTimeOffset UpdatedAt);

/// <summary>A page of the editors' list, ordered by slug; <see cref="NextCursor"/> is null on the last.</summary>
public sealed record AdminRecipePageServiceModel(
    IReadOnlyList<AdminRecipeSummaryServiceModel> Items, string? NextCursor);

/// <summary>Recipes' stable error codes (<c>.claude/rules/api-contract.md</c>, "Shapes").</summary>
public static class RecipeErrorCodes
{
    /// <summary>A missing title, a slug that is not one, or words longer than the columns that hold them.</summary>
    public const string RecipeInvalid = "recipes.recipe.invalid";

    /// <summary>No recipe with that id or slug, or none this caller may see. The same answer either way.</summary>
    public const string RecipeNotFound = "recipes.recipe.not_found";

    /// <summary>
    /// The slug belongs to another recipe, or to one that had it before: a slug is never reused, because the old
    /// link still has to lead to the recipe that earned it. A state conflict with no retry: choose another, and the
    /// screen keeps what was typed.
    /// </summary>
    public const string SlugTaken = "recipes.recipe.slug_taken.conflict";

    /// <summary>
    /// The save was made from a version that is no longer the latest: another editor saved first. Nothing was
    /// written; read again, and the screen keeps what the editor typed.
    /// </summary>
    [RetryAdvice(ProblemRetry.Reread)]
    public const string Stale = "recipes.recipe.stale.conflict";

    /// <summary>
    /// A picture the recipe named is not one Media has told Recipes about. It may be still rendering, it may have
    /// been refused, or it may never have existed — Recipes cannot tell those apart, because its projection holds
    /// ready pictures and nothing else. Waiting and asking again is the only thing a caller can usefully do, which
    /// is what <c>later</c> says; it is not a promise that the picture will arrive.
    /// </summary>
    [RetryAdvice(ProblemRetry.Later)]
    public const string PictureNotReady = "recipes.recipe.picture_not_ready.conflict";

    /// <summary>
    /// The picture exists and is ready, and was uploaded for something else — a profile picture, a review's
    /// photograph. A recipe shows a recipe photograph. Waiting changes nothing, so this is not a conflict.
    /// </summary>
    public const string PictureNotARecipePhoto = "recipes.recipe.picture_not_a_recipe_photo.unprocessable";

    /// <summary>
    /// The recipe cannot be published from the state it is in. Only a draft is published; a recipe moderation has
    /// hidden, or an editor has retired, leaves that state by its own command and not by this route.
    /// </summary>
    public const string NotPublishable = "recipes.recipe.not_publishable.conflict";
}

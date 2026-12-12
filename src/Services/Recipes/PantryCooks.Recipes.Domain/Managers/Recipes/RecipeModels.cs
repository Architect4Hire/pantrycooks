using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Recipes.Domain.Managers.Scaling;
using PantryCooks.Recipes.Domain.Managers.Tags;
using PantryCooks.Recipes.Domain.Managers.Taxonomy;

namespace PantryCooks.Recipes.Domain.Managers.Recipes;

/// <summary>
/// One line of a recipe's ingredients, as an editor sends it (RC-02's row, RP.1.4).
/// </summary>
/// <param name="Id">
/// The line to keep, which keeps its id and every step reference to it, or null to add one. A line the recipe has
/// and the request does not name is removed, and every step that referenced it loses that reference with a warning
/// (PC-118). On a create there is nothing to identify, so an id is refused.
/// </param>
/// <param name="Text">The line as its author wrote it — "2 tbsp olive oil". Required; blank is refused.</param>
public sealed record RecipeIngredientLineViewModel(Guid? Id = null, string? Text = null);

/// <summary>
/// One group of a recipe's ingredients, as an editor sends it (RC-03), with the lines in it. Its position is where
/// it sits in the list it arrives in, so reordering is sending the same groups in a different order; a line's
/// position is likewise where it sits in <paramref name="Lines"/>.
/// </summary>
/// <param name="Id">
/// The group to keep, which keeps its id, or null to add one. A group the recipe has and the request does not name
/// is deleted with its lines; on a create there is nothing to identify, so an id is refused.
/// </param>
/// <param name="Name">
/// The heading — "For the sauce" — or null for an unnamed group. Blank is unnamed. A recipe may leave one group
/// unnamed and no more, and two groups may not share a name.
/// </param>
/// <param name="Lines">
/// The lines in it, in order. Null and empty both mean the group has none — unlike the group lists themselves,
/// where null means "leave the grouping alone" (PC-116), because a group that is named at all is being written.
/// </param>
public sealed record RecipeIngredientGroupViewModel(
    Guid? Id = null, string? Name = null, IReadOnlyList<RecipeIngredientLineViewModel?>? Lines = null);

/// <summary>
/// One step of a recipe's method, as an editor sends it (RC-04).
/// </summary>
/// <param name="Id">The step to keep, which keeps its id, or null to add one. An id on a create is refused.</param>
/// <param name="Text">What to do. Required; blank is refused.</param>
/// <param name="PictureAssetId">
/// A Media asset id for a photograph of this step, or null. It must be a recipe photograph Media has made ready,
/// exactly as the recipe's own hero picture must be.
/// </param>
/// <param name="TimerSeconds">
/// How long the step takes unattended, in seconds, or null for a step that is not timed. Between
/// <see cref="RecipeStepLimits.MinTimerSeconds"/> and <see cref="RecipeStepLimits.MaxTimerSeconds"/>.
/// </param>
/// <param name="IngredientLineIds">
/// The ingredient lines this step uses, by id. Each must be a line this recipe has; one the same save removes is
/// dropped with a warning rather than refused, and one that names no line of this recipe at all is refused
/// (PC-118). A line created in the same request cannot be referenced in it, because it has no id yet (PC-120).
/// </param>
public sealed record RecipeStepViewModel(
    Guid? Id = null,
    string? Text = null,
    Guid? PictureAssetId = null,
    int? TimerSeconds = null,
    IReadOnlyList<Guid>? IngredientLineIds = null);

/// <summary>One group of a recipe's method, as an editor sends it, with the steps in it.</summary>
/// <param name="Id">The group to keep, or null to add one. A group not named is deleted with its steps.</param>
/// <param name="Name">The heading, or null for an unnamed group; by the same rules as an ingredient group's.</param>
/// <param name="Steps">The steps in it, in order. Null and empty both mean the group has none.</param>
public sealed record RecipeStepGroupViewModel(
    Guid? Id = null, string? Name = null, IReadOnlyList<RecipeStepViewModel?>? Steps = null);

/// <summary>
/// How long a recipe takes, as an editor enters it (RC-05): three parts, each a whole number of minutes from 0 to
/// <see cref="RecipeFactLimits.MaxMinutes"/>, or null when the author did not say. 0 is an answer — a no-cook salad's
/// cook time — and null is not one.
/// </summary>
/// <param name="PrepMinutes">Hands-on preparation, in minutes.</param>
/// <param name="CookMinutes">Cooking, in minutes; 0 when there is none.</param>
/// <param name="RestMinutes">Resting, chilling, rising or marinating, in minutes.</param>
/// <param name="TotalMinutes">
/// <b>Always refused.</b> Total time is worked out by the server from the three parts every time the recipe is
/// read, and is never entered (RC-05, PC-122). The field is named here only so that sending one is refused under its
/// own path rather than silently dropped (PC-123).
/// </param>
public sealed record RecipeTimesViewModel(
    int? PrepMinutes = null, int? CookMinutes = null, int? RestMinutes = null, int? TotalMinutes = null);

/// <summary>
/// What a recipe makes, as an editor enters it (RC-05): the author's own wording, the measured batch and the serving
/// count, kept apart (<c>.claude/rules/recipes.md</c>). The batch arrived with RP.1.8's quantity type (PC-124).
/// </summary>
/// <param name="Text">The author's wording, as written: "About 24 cookies". Blank is none.</param>
/// <param name="Servings">
/// How many it serves: a whole number from <see cref="RecipeFactLimits.MinServings"/> to
/// <see cref="RecipeFactLimits.MaxServings"/>, or null. What scaling (CK-01) will scale from.
/// </param>
/// <param name="Batch">The measured batch — "2 loaves", "22–26 cookies" — or null. Replaced like every fact (PC-126).</param>
public sealed record RecipeYieldViewModel(string? Text = null, int? Servings = null, RecipeYieldBatchViewModel? Batch = null);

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
/// The ingredient groups with their lines, in order, or null for one unnamed empty group. A recipe always has at
/// least one group, so a recipe created without any is created with one and nothing in the schema has to cope with
/// none (RC-03).
/// </param>
/// <param name="StepGroups">The step groups with their steps, in order, or null for one unnamed empty group.</param>
/// <param name="Times">Its prep, cook and rest times, or null when the author gave none.</param>
/// <param name="Yield">What it makes and how many it serves, or null.</param>
/// <param name="Difficulty">One of <see cref="RecipeDifficulties"/>, or null.</param>
/// <param name="Taxonomy">Its managed taxonomy terms by facet, or null for none (RC-06).</param>
public sealed record CreateRecipeViewModel(
    string? Title = null,
    string? Slug = null,
    string? Summary = null,
    Guid? HeroPictureAssetId = null,
    IReadOnlyList<Guid>? GalleryAssetIds = null,
    IReadOnlyList<RecipeIngredientGroupViewModel?>? IngredientGroups = null,
    IReadOnlyList<RecipeStepGroupViewModel?>? StepGroups = null,
    RecipeTimesViewModel? Times = null,
    RecipeYieldViewModel? Yield = null,
    string? Difficulty = null,
    RecipeTaxonomyViewModel? Taxonomy = null);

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
/// The ingredient groups with their lines, in order. A group or a line named by its id is kept; one named without
/// an id is added; one the recipe has and this list does not name is deleted. <b>Null leaves the recipe's
/// grouping, lines and steps exactly as they are</b>; an explicit empty list clears them back to one unnamed empty
/// group (PC-116).
/// </param>
/// <param name="StepGroups">The step groups with their steps, in order, by the same rules.</param>
/// <param name="Times">Its prep, cook and rest times. Null, or a part left out, clears it.</param>
/// <param name="Yield">What it makes and how many it serves. Null, or a part left out, clears it.</param>
/// <param name="Difficulty">One of <see cref="RecipeDifficulties"/>, or null to clear it.</param>
/// <param name="Taxonomy">
/// Its managed taxonomy terms by facet. Null, or a facet left out, clears them (PC-131); a retired term the recipe
/// already has is kept only when it is sent back.
/// </param>
/// <param name="Version">The version the editor read, so a save from an older one is refused.</param>
/// <remarks>
/// This is a <c>PUT</c>, so it replaces: an omitted field is a field set to nothing, and the summary, the hero
/// picture, the gallery, the times, the yield, the difficulty and the taxonomy terms are all cleared by omitting them
/// (PC-126, PC-131). <paramref name="Slug"/>,
/// <paramref name="IngredientGroups"/> and <paramref name="StepGroups"/> are the exceptions, and each for the same
/// reason — what an omission would destroy cannot be put back. A rename never frees the old slug again; a dropped
/// group takes the recipe's ingredients and method with it (PC-116). Those three are changed only when the request
/// says so by name.
/// </remarks>
public sealed record SaveRecipeViewModel(
    int Version,
    string? Title = null,
    string? Slug = null,
    string? Summary = null,
    Guid? HeroPictureAssetId = null,
    IReadOnlyList<Guid>? GalleryAssetIds = null,
    IReadOnlyList<RecipeIngredientGroupViewModel?>? IngredientGroups = null,
    IReadOnlyList<RecipeStepGroupViewModel?>? StepGroups = null,
    RecipeTimesViewModel? Times = null,
    RecipeYieldViewModel? Yield = null,
    string? Difficulty = null,
    RecipeTaxonomyViewModel? Taxonomy = null);

/// <summary>What publishing a recipe takes: the version the editor read, so two editors cannot both publish.</summary>
/// <param name="Version">The version the recipe was read at.</param>
public sealed record PublishRecipeViewModel(int Version);

/// <summary>
/// The test kitchen's verdict on a recipe (<c>PUT /api/v1/admin/recipes/{recipeId}/test-kitchen</c>, RC-10): the
/// <c>TestKitchen</c> role's alone (PC-138).
/// </summary>
/// <param name="Version">The version the recipe was read at.</param>
/// <param name="Tested">
/// True to mark it tested, false to take the mark off. Required: one left out is refused rather than read as false,
/// which would take the mark off and lose its date.
/// </param>
public sealed record TestKitchenViewModel(int Version, bool? Tested);

/// <summary>
/// Whether the test kitchen has tested a recipe (RC-10): what a page's "Tested" badge (<c>pc-recipe-card</c>) is
/// drawn from. Never set by a model and never by an editor (PC-138).
/// </summary>
/// <param name="Tested">Whether it carries the test kitchen's mark.</param>
/// <param name="TestedAt">When it was marked, or null when it is not tested.</param>
public sealed record RecipeTestKitchenServiceModel(bool Tested, DateTimeOffset? TestedAt);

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

/// <summary>One line of a recipe's ingredients, as a page draws it.</summary>
/// <param name="Id">
/// The line. What a step's <c>ingredientLineIds</c> names, so a page can highlight the lines a step uses.
/// </param>
/// <param name="Text">
/// The line as its author wrote it: what a page shows, always. The parse is beside it and never in place of it.
/// </param>
/// <param name="Structure">
/// The line in structure — amount, unit, ingredient (RP.1.8, RC-02) — when its parse is one used without a person
/// (<c>parsed</c> or <c>confirmed</c>); null while it waits for one, and for a line no save has parsed yet. Always the
/// amounts as written, at any serving count.
/// </param>
/// <param name="Scaled">
/// The line at the serving count the read asked for (RP.2.1, CK-01), or null when the read is not scaled — no count
/// was asked, the recipe does not say how many it serves, or the count asked is the one it serves, when the author's
/// text is already right.
/// </param>
public sealed record RecipeIngredientLineServiceModel(
    Guid Id, string Text, RecipeLineStructureServiceModel? Structure, RecipeScaledLineServiceModel? Scaled = null);

/// <summary>
/// One step of a recipe's method, as a page draws it (RC-04), and as its editors see it.
/// </summary>
/// <param name="Id">The step, stable for its life.</param>
/// <param name="Number">
/// The number a cook reads: 1 to n across the whole method, running on through every group heading. The server's
/// arithmetic, not the page's (<c>.claude/rules/frontend.md</c>), so the browser, the SSR render and the apps
/// cannot disagree about which step is step 7 (PC-117).
/// </param>
/// <param name="Text">What to do, as its author wrote it.</param>
/// <param name="Picture">A photograph of this step, or null. The same shape as the recipe's own pictures.</param>
/// <param name="TimerSeconds">
/// How long it takes unattended, in seconds, or null. Seconds, not a formatted duration: the page writes the words
/// ("Start 15-min timer") and the timer itself counts in seconds (<c>pc-timer-button</c>).
/// </param>
/// <param name="IngredientLineIds">
/// The ingredient lines this step uses, in those lines' own order; empty when it names none. Every id here is a
/// line this recipe still has, so a page can highlight them without checking (PC-118).
/// </param>
public sealed record RecipeStepServiceModel(
    Guid Id,
    int Number,
    string Text,
    RecipePictureServiceModel? Picture,
    int? TimerSeconds,
    IReadOnlyList<Guid> IngredientLineIds);

/// <summary>
/// One group of a recipe's ingredients, as a page draws it (RC-03), with the lines in it.
/// </summary>
/// <param name="Id">The group, which its lines belong to.</param>
/// <param name="Heading">
/// The heading to draw, or null when there is none to draw. A heading separates, so a recipe with a single group
/// has nothing to separate from and this is null even when the group has a name — the name is kept, and comes back
/// the moment a second group makes a heading worth drawing. The server decides this, not the page
/// (<c>.claude/rules/frontend.md</c>: the browser renders the server's figures).
/// </param>
/// <param name="Lines">The lines in it, in the author's order; empty when it has none.</param>
public sealed record RecipeIngredientGroupServiceModel(
    Guid Id, string? Heading, IReadOnlyList<RecipeIngredientLineServiceModel> Lines);

/// <summary>One group of a recipe's method, with the steps in it; the heading by the same rule.</summary>
/// <param name="Id">The group, which its steps belong to.</param>
/// <param name="Heading">The heading to draw, or null when there is none.</param>
/// <param name="Steps">The steps in it, in the author's order; empty when it has none.</param>
public sealed record RecipeStepGroupServiceModel(
    Guid Id, string? Heading, IReadOnlyList<RecipeStepServiceModel> Steps);

/// <summary>
/// How long a recipe takes (RC-05): the parts its author entered and the total the server worked out from them.
/// Present only when the author entered at least one part, so a page that has this has a total to show.
/// </summary>
/// <param name="PrepMinutes">Hands-on preparation, in minutes, or null when the author did not say.</param>
/// <param name="CookMinutes">Cooking, in minutes, or null; 0 is a recipe with no cooking.</param>
/// <param name="RestMinutes">Resting, chilling, rising or marinating, in minutes, or null.</param>
/// <param name="TotalMinutes">
/// The sum of the parts above that were entered (PC-122). Computed by the server on every read and stored nowhere,
/// so it can never disagree with its parts; the page formats it ("1 hr 15 min") and adds nothing.
/// </param>
public sealed record RecipeTimesServiceModel(int? PrepMinutes, int? CookMinutes, int? RestMinutes, int TotalMinutes);

/// <summary>
/// What a recipe makes (RC-05): the author's wording, the measured batch and the serving count, kept apart. Present
/// only when the author gave at least one.
/// </summary>
/// <param name="Text">The author's wording, as written: "About 24 cookies". Null when they gave only a count.</param>
/// <param name="Servings">How many it serves, a whole number of at least one, or null.</param>
/// <param name="Batch">The measured batch (RP.1.8), or null.</param>
public sealed record RecipeYieldServiceModel(string? Text, int? Servings, RecipeYieldBatchServiceModel? Batch = null);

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
/// <param name="Times">Its times with the total worked out, or null when its author gave none.</param>
/// <param name="Yield">What it makes and how many it serves, or null when its author gave neither.</param>
/// <param name="Difficulty">One of <see cref="RecipeDifficulties"/>, or null.</param>
/// <param name="Taxonomy">
/// Its offered taxonomy terms by facet, each list in its editor's order and empty when it has none; never null.
/// </param>
/// <param name="Source">
/// Where it came from: one of <c>community</c>, <c>editorial</c>, <c>pantrypress</c>, <c>creatorpantry</c> — never
/// <c>imported</c> or <c>ai-adapted</c>, which are never public (PC-136).
/// </param>
/// <param name="TestKitchen">Whether the test kitchen has tested it, and when.</param>
/// <param name="HeroPicture">The picture at the top of the page, or null.</param>
/// <param name="Gallery">The rest of its pictures, in order; empty when it has none.</param>
/// <param name="IngredientGroups">
/// Its ingredient groups with their lines, in the author's order; never empty, though a group may hold no lines.
/// </param>
/// <param name="StepGroups">Its step groups with their steps, in order; never empty, though a group may hold none.</param>
/// <remarks>
/// There is no <c>video</c> field. The column exists (<c>Recipe.VideoAssetId</c>) so the prompt that brings video
/// adds behaviour rather than a schema change, but Media cannot hold a video until ED-03 (RP.10.17) and an optional
/// field added then is a compatible change (<c>.claude/rules/api-contract.md</c>, "Compatibility") — whereas a
/// field shipped now, typed as a picture, would freeze the wrong shape into the contract.
/// </remarks>
/// <param name="PublishedAt">When it first became public.</param>
/// <param name="UpdatedAt">When it last changed.</param>
/// <param name="Tags">
/// Its diet tags and allergen flags (RP.1.9): every one, in its state, worked out from its ingredients on this read or
/// set by a moderator. Labels, never claims: "not confirmed" is never "free of".
/// </param>
/// <param name="Scaling">
/// How this read was scaled (RP.2.1), when it asked for a serving count and the recipe says how many it serves; null
/// otherwise. Only the ingredient lines' <c>scaled</c> parts change: the method, the times and the yield are as written.
/// </param>
/// <param name="Units">
/// The measuring system the recipe is written in and the one the read asked for (RP.2.2): always present on a public
/// read. A line's <c>scaled</c> part is the line in the system asked for, as well as at the count asked for.
/// </param>
public sealed record RecipeServiceModel(
    Guid Id,
    string Slug,
    string? RedirectedFromSlug,
    string Title,
    string? Summary,
    RecipeTimesServiceModel? Times,
    RecipeYieldServiceModel? Yield,
    string? Difficulty,
    RecipeTaxonomyServiceModel Taxonomy,
    string Source,
    RecipeTestKitchenServiceModel TestKitchen,
    RecipePictureServiceModel? HeroPicture,
    IReadOnlyList<RecipePictureServiceModel> Gallery,
    IReadOnlyList<RecipeIngredientGroupServiceModel> IngredientGroups,
    IReadOnlyList<RecipeStepGroupServiceModel> StepGroups,
    DateTimeOffset? PublishedAt,
    DateTimeOffset UpdatedAt,
    RecipeTagsServiceModel Tags,
    RecipeScalingServiceModel? Scaling = null,
    RecipeUnitsServiceModel? Units = null);

/// <summary>
/// One ingredient group as its editors see it: the name as it was typed, whether or not a page would draw it.
/// </summary>
/// <param name="Id">The group, to name on the next save to keep it and everything in it.</param>
/// <param name="Name">The name an editor typed, or null for an unnamed group.</param>
/// <param name="Lines">
/// The lines in it, in order, each with its parse; each to name by its id on the next save to keep it.
/// </param>
public sealed record AdminRecipeIngredientGroupServiceModel(
    Guid Id, string? Name, IReadOnlyList<AdminRecipeIngredientLineServiceModel> Lines);

/// <summary>One step group as its editors see it, with the steps in it.</summary>
/// <param name="Id">The group, to name on the next save to keep it.</param>
/// <param name="Name">The name an editor typed, or null for an unnamed group.</param>
/// <param name="Steps">The steps in it, in order.</param>
public sealed record AdminRecipeStepGroupServiceModel(
    Guid Id, string? Name, IReadOnlyList<RecipeStepServiceModel> Steps);

/// <summary>
/// Something a write did that its caller should know about, having done it anyway. Not an error: the request
/// succeeded, and this says what it cost.
/// </summary>
/// <remarks>
/// There is exactly one of these today: a step referenced an ingredient line the same save removed, so the
/// reference was dropped rather than left dangling (RP.1.4's restriction, PC-118). Refusing the save instead would
/// make deleting a line impossible until every step that mentions it has been edited, which is not what an editor
/// deleting a line means; and keeping the reference is the dangling row the restriction forbids. The path is the
/// field it is about, as a field error's is, so a form can show it beside the step (<c>pc-field</c> warnings,
/// <c>pc-validation-summary</c> severity <c>warning</c>).
/// </remarks>
/// <param name="Path">The request field it is about — <c>stepGroups[1].steps[0].ingredientLineIds</c>.</param>
/// <param name="Message">What happened, in a sentence an editor can read.</param>
public sealed record RecipeWarningServiceModel(string Path, string Message);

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
/// <param name="Times">Its times with the total worked out, or null when none was entered.</param>
/// <param name="Yield">What it makes and how many it serves, or null.</param>
/// <param name="Difficulty">One of <see cref="RecipeDifficulties"/>, or null.</param>
/// <param name="Taxonomy">Every taxonomy term it has by facet, retired ones marked; never null.</param>
/// <param name="AuthorAccountId">
/// The account that wrote it, or null once that account is deleted (PC-137) or for a recipe created before anyone
/// recorded it. An opaque id for the editors; a page's byline is a profile's, and arrives with RP.4.3 (PC-139).
/// </param>
/// <param name="Source">One of <see cref="RecipeSources"/>.</param>
/// <param name="TestKitchen">Whether the test kitchen has tested it, and when.</param>
/// <param name="HeroPicture">The hero picture, or null.</param>
/// <param name="Gallery">The gallery, in order.</param>
/// <param name="IngredientGroups">Its ingredient groups with their lines, in order; never empty.</param>
/// <param name="StepGroups">Its step groups with their steps, in order; never empty.</param>
/// <param name="CreatedAt">When it was created.</param>
/// <param name="UpdatedAt">When it last changed.</param>
/// <param name="PublishedAt">When it first became public, or null.</param>
/// <param name="Warnings">
/// What this write did that the editor should know about, having done it anyway; empty on a read and on a write
/// that cost nothing (PC-118).
/// </param>
public sealed record AdminRecipeServiceModel(
    Guid Id,
    string Slug,
    IReadOnlyList<string> RetiredSlugs,
    string Title,
    string? Summary,
    string Status,
    int Version,
    RecipeTimesServiceModel? Times,
    RecipeYieldServiceModel? Yield,
    string? Difficulty,
    AdminRecipeTaxonomyServiceModel Taxonomy,
    Guid? AuthorAccountId,
    string Source,
    RecipeTestKitchenServiceModel TestKitchen,
    RecipePictureServiceModel? HeroPicture,
    IReadOnlyList<RecipePictureServiceModel> Gallery,
    IReadOnlyList<AdminRecipeIngredientGroupServiceModel> IngredientGroups,
    IReadOnlyList<AdminRecipeStepGroupServiceModel> StepGroups,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? PublishedAt,
    IReadOnlyList<RecipeWarningServiceModel> Warnings,
    AdminRecipeTagsServiceModel Tags);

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
    /// <summary>
    /// A missing title, a slug that is not one, words longer than the columns that hold them, or a taxonomy key that
    /// is not on the managed list (RP.1.6).
    /// </summary>
    public const string RecipeInvalid = "recipes.recipe.invalid";

    /// <summary>No recipe with that id or slug, or none this caller may see. The same answer either way.</summary>
    public const string RecipeNotFound = "recipes.recipe.not_found";

    /// <summary>A page of the recipes' sitemap past the last one, or below the first (RP.1.12).</summary>
    public const string SitemapPageNotFound = "recipes.sitemap_page.not_found";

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

    /// <summary>
    /// The test kitchen tests editorial recipes only (ED-01): a community, syndicated, imported or AI-adapted recipe
    /// is never marked tested. A recipe's source never changes, so waiting changes nothing; not a conflict.
    /// </summary>
    public const string NotTestable = "recipes.recipe.not_testable.unprocessable";
}

namespace PantryCooks.Recipes.Domain.Managers.Recipes;

/// <summary>
/// Where a recipe is in its life (<c>.claude/rules/recipes.md</c>, "Sources and states"). Every name is here so the
/// column's values are the published vocabulary from the first migration; RP.1.2 implements only the two
/// transitions it owns — a draft becomes published, and a published recipe stays published while it is renamed.
/// </summary>
/// <remarks>
/// <see cref="Submitted"/> and <see cref="InReview"/> are the community submission's, and a recipe reaches
/// <see cref="Published"/> or <see cref="Hidden"/> from them only on Community's <c>ModerationDecided</c>;
/// <see cref="Retired"/> is an editor's command. Each arrives with the prompt that owns the transition, so nothing
/// here moves a recipe into a state no code can take it out of.
/// </remarks>
public static class RecipeStatuses
{
    /// <summary>Being written. Never public, and never in a sitemap or an index.</summary>
    public const string Draft = "draft";

    /// <summary>Sent for moderation by its author. Arrives with the submission prompt (CM-01).</summary>
    public const string Submitted = "submitted";

    /// <summary>A moderator has it. Arrives with the moderation queue (CM-07).</summary>
    public const string InReview = "in-review";

    /// <summary>Public: this is the only state an anonymous read ever returns.</summary>
    public const string Published = "published";

    /// <summary>Taken down by moderation. 404 publicly, and visible to its author with the reason (CM-07).</summary>
    public const string Hidden = "hidden";

    /// <summary>Withdrawn for good by an editor. Its slug keeps redirecting; it is not public.</summary>
    public const string Retired = "retired";

    public static IReadOnlyList<string> All { get; } = [Draft, Submitted, InReview, Published, Hidden, Retired];

    /// <summary>The states an anonymous visitor may be shown. One, deliberately.</summary>
    public static IReadOnlyList<string> PubliclyVisible { get; } = [Published];
}

/// <summary>
/// Where a recipe came from (RC-10, <c>.claude/rules/recipes.md</c>, "Sources and states"). Set by the route that
/// creates the recipe and never changed, so it is never a field a client sends (RP.1.7, PC-135).
/// </summary>
/// <remarks>
/// All six names are here from the first migration that has the column, so a value the next prompt writes is already
/// published vocabulary. Only <see cref="Editorial"/> is written today, by the editors' create; community submission
/// (CM-01), syndication (PF-02, PF-03), URL import and AI adaptation each write theirs.
/// </remarks>
public static class RecipeSources
{
    /// <summary>Submitted by a member and published through moderation (CM-01).</summary>
    public const string Community = "community";

    /// <summary>Written by PantryCooks' editors: the only kind the test kitchen tests (ED-01).</summary>
    public const string Editorial = "editorial";

    /// <summary>Syndicated from a PantryPress creator, keeping the source's canonical URL (PF-02).</summary>
    public const string PantryPress = "pantrypress";

    /// <summary>Published from CreatorPantry after review (PF-03).</summary>
    public const string CreatorPantry = "creatorpantry";

    /// <summary>A private copy one account saved from a URL. Never public, never indexed.</summary>
    public const string Imported = "imported";

    /// <summary>A private variant AI made for one account. Never public, never indexed, never tested.</summary>
    public const string AiAdapted = "ai-adapted";

    public static IReadOnlyList<string> All { get; } = [Community, Editorial, PantryPress, CreatorPantry, Imported, AiAdapted];

    /// <summary>
    /// The sources a visitor may ever be shown. <see cref="Imported"/> and <see cref="AiAdapted"/> are account-owned
    /// copies and are never public, whatever state a row claims (PC-136).
    /// </summary>
    public static IReadOnlyList<string> Publishable { get; } = [Community, Editorial, PantryPress, CreatorPantry];

    /// <summary>
    /// The publishable sources whose canonical URL is PantryCooks' own page, and so the ones a sitemap lists
    /// (RP.1.12, PC-170). A syndicated <see cref="PantryPress"/> recipe keeps its source's canonical URL
    /// (<c>.claude/rules/recipes.md</c>), and a sitemap lists only URLs that are their own canonical.
    /// </summary>
    public static IReadOnlyList<string> OwnCanonical { get; } = [Community, Editorial, CreatorPantry];

    /// <summary>The one source the test kitchen may mark tested (ED-01; AI never passes for tested).</summary>
    public const string Testable = Editorial;
}

/// <summary>
/// One recipe: its title, the slug it is read by, its summary, the pictures and video it shows (RC-01), the groups
/// its ingredients and its method are divided into (RC-03) and its times, yield and difficulty (RC-05). The parsed
/// lines, taxonomy, author and diet tags are the prompts that follow (RP.1.6–RP.1.9); this is the aggregate root
/// they hang from.
/// </summary>
/// <remarks>
/// Published content rather than account-owned (<c>.claude/rules/tenancy.md</c>, "Data zones"): a published recipe
/// is what an anonymous visitor's page is served, so the row carries no owner key and no query filter hides it. Its
/// author is an author key (<see cref="AuthorAccountId"/>) that an account's deletion clears, never an
/// <c>IAccountOwned</c> filter (PC-88, RP.1.7).
/// </remarks>
public sealed class Recipe
{
    public Guid Id { get; set; }

    /// <summary>
    /// The slug it is read by now. Denormalised from <see cref="RecipeSlug"/> so a read and a listing need no join;
    /// exactly one <see cref="RecipeSlug"/> of this recipe is current, and it is this one.
    /// </summary>
    public string Slug { get; set; } = string.Empty;

    /// <summary>The author's own title, kept as they wrote it.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>The sentence or two under the title. Optional: a recipe may stand on its title alone.</summary>
    public string? Summary { get; set; }

    /// <summary>One of <see cref="RecipeStatuses"/>.</summary>
    public string Status { get; set; } = RecipeStatuses.Draft;

    /// <summary>
    /// The Media asset shown at the top of the page, or null. An id, never a URL: the bytes are Media's, and the
    /// facts the page draws it from come from <c>Media.MediaReady.v1</c>.
    /// </summary>
    public Guid? HeroPictureAssetId { get; set; }

    /// <summary>
    /// The Media asset of the recipe's video, or null — and null is all it can be until Media can hold a video
    /// (ED-03, RP.10.17). The column exists from the first migration so that prompt adds behaviour, not a schema
    /// change.
    /// </summary>
    public Guid? VideoAssetId { get; set; }

    /// <summary>
    /// Hands-on preparation, in minutes, or null when the author did not say (RC-05). Total time has no column: it
    /// is the sum of the parts, worked out on every read (PC-122).
    /// </summary>
    public int? PrepMinutes { get; set; }

    /// <summary>Cooking, in minutes, or null; 0 is a recipe with no cooking.</summary>
    public int? CookMinutes { get; set; }

    /// <summary>Resting, chilling, rising or marinating, in minutes, or null.</summary>
    public int? RestMinutes { get; set; }

    /// <summary>The author's own words for what it makes — "About 24 cookies" — or null.</summary>
    public string? YieldText { get; set; }

    /// <summary>How many it serves, a whole number of at least one, or null.</summary>
    public int? Servings { get; set; }

    /// <summary>
    /// The measured batch's amount (RP.1.8, PC-124's deferral): <c>amount</c> or <c>range</c>, or null when the author
    /// gave none. "2 loaves", "22–26 cookies".
    /// </summary>
    public string? YieldBatchKind { get; set; }

    public long? YieldBatchLowNumerator { get; set; }

    public long? YieldBatchLowDenominator { get; set; }

    public long? YieldBatchHighNumerator { get; set; }

    public long? YieldBatchHighDenominator { get; set; }

    /// <summary>Catalog's unit key for the batch, or null — a loaf, a cookie, is no unit Catalog has.</summary>
    public string? YieldBatchUnitKey { get; set; }

    /// <summary>The author's own word for what the batch is counted in: "loaves", "cookies".</summary>
    public string? YieldBatchUnitText { get; set; }

    /// <summary>One of <see cref="RecipeDifficulties"/>, or null.</summary>
    public string? Difficulty { get; set; }

    /// <summary>
    /// The account that wrote it, from the session that created it and never from a request (RP.1.7, PC-134). Null
    /// once that account has been deleted — the recipe stays and its byline goes (PC-137) — and for a recipe created
    /// before anyone recorded who wrote it.
    /// </summary>
    public Guid? AuthorAccountId { get; set; }

    /// <summary>One of <see cref="RecipeSources"/>: set when the recipe is created and never changed.</summary>
    public string Source { get; set; } = RecipeSources.Editorial;

    /// <summary>
    /// When the test kitchen marked it tested, or null when it is not (RC-10). Written only by Editorial's
    /// <c>RecipeTested</c> since RP.4.2, which is where the test kitchen records a verdict (ED-01); no route of
    /// Recipes' own sets it, RP.1.7's interim one having been retired with that change (PC-138).
    /// </summary>
    public DateTimeOffset? TestedAt { get; set; }

    /// <summary>
    /// What the kitchen found, in the tester's own words, or null (ED-01, RP.4.2). Shown on the recipe's own page
    /// beside the badge, so a reader can see what the mark rests on. Editorial's words, kept here because the page
    /// that draws them is Recipes'; untrusted text wherever it is shown.
    /// </summary>
    public string? TesterNotes { get; set; }

    /// <summary>
    /// Which of Editorial's verdicts about this recipe is the one in effect (ED-01, RP.4.2); 0 before any has
    /// arrived. A message older than this is ignored, so a withdrawal and a fresh test delivered out of order cannot
    /// leave a badge up that the kitchen has taken down (<c>.claude/rules/messaging.md</c>, "Consuming").
    /// </summary>
    public long TestRevision { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>When it first became public, or null. A rename does not change it.</summary>
    public DateTimeOffset? PublishedAt { get; set; }

    /// <summary>The optimistic-concurrency token every change names (<c>.claude/rules/api-contract.md</c>).</summary>
    public int Version { get; set; }

    /// <summary>
    /// The revision of the last <c>Recipes.RecipeVersionPublished.v1</c> written about it, or 0 before the first
    /// (RP.1.13, PC-178). Not <see cref="Version"/>: a re-swept parse or an erased picture changes what the public is
    /// shown without an editor's version moving, and every such change must order after the one before it.
    /// </summary>
    public long PublicRevision { get; set; }

    public ICollection<RecipeGalleryItem> Gallery { get; } = [];

    public ICollection<RecipeSlug> Slugs { get; } = [];

    /// <summary>Its ingredient groups, at least one of them (RC-03). Each holds its lines (RP.1.4), parsed (RP.1.8).</summary>
    public ICollection<RecipeIngredientGroup> IngredientGroups { get; } = [];

    /// <summary>Its step groups, at least one. The steps in them arrive with RP.1.4.</summary>
    public ICollection<RecipeStepGroup> StepGroups { get; } = [];
}

/// <summary>
/// One slug a recipe has had. The current one and every retired one are rows here, so uniqueness across both is a
/// single index and a read by slug is a single seek (RC-01, NF-06).
/// </summary>
/// <remarks>
/// A rename never frees the old slug: a link someone wrote down, or a search engine indexed, keeps working, and the
/// read answers the canonical recipe naming the slug that was asked for. A slug is therefore never reused by
/// another recipe either — the uniqueness is over every slug ever issued, not over the live ones.
/// </remarks>
public sealed class RecipeSlug
{
    /// <summary>The slug itself, which is the key: no two recipes can ever have had the same one.</summary>
    public string Slug { get; set; } = string.Empty;

    public Guid RecipeId { get; set; }

    /// <summary>Whether this is the slug the recipe is read by now. Exactly one per recipe is.</summary>
    public bool IsCurrent { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When it stopped being current, or null while it is.</summary>
    public DateTimeOffset? RetiredAt { get; set; }
}

/// <summary>One picture in a recipe's gallery, in the order an editor put it (RC-01).</summary>
public sealed class RecipeGalleryItem
{
    public Guid Id { get; set; }

    public Guid RecipeId { get; set; }

    /// <summary>The Media asset. An id, never a URL.</summary>
    public Guid AssetId { get; set; }

    /// <summary>Its place in the gallery, from 1. Stable: a reorder rewrites every position.</summary>
    public int Position { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

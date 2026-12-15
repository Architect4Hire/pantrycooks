using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Recipes.Domain.Managers.Tags;
using PantryCooks.Recipes.Domain.Managers.Taxonomy;

namespace PantryCooks.Recipes.Domain.Managers.Recipes;

/// <summary>
/// A new recipe a member is writing (<c>POST /api/v1/me/submissions</c>, CM-01, RP.3.5). The same content an
/// editor's create takes, less the slug: a submission's slug is the server's, taken from the title, and the author
/// neither chooses it nor is shown it (PC-306).
/// </summary>
/// <remarks>
/// Its author is the signed-in account and its source is <c>community</c>; neither is ever a field of the request
/// (PC-134, PC-135). It is created as a draft, and nothing a draft holds is public.
/// </remarks>
/// <param name="Title">The title, as they wrote it. Required; a recipe is identified by it before it has anything else.</param>
/// <param name="Summary">The sentence or two under the title, or null.</param>
/// <param name="HeroPictureAssetId">A Media asset id of the author's own, or null.</param>
/// <param name="GalleryAssetIds">Media asset ids of the author's own, in order, or null for no gallery.</param>
/// <param name="IngredientGroups">The ingredient groups with their lines, or null for one unnamed empty group.</param>
/// <param name="StepGroups">The step groups with their steps, or null for one unnamed empty group.</param>
/// <param name="Times">Its prep, cook and rest times, or null.</param>
/// <param name="Yield">What it makes and how many it serves, or null.</param>
/// <param name="Difficulty">One of <see cref="RecipeDifficulties"/>, or null.</param>
/// <param name="Taxonomy">Its managed taxonomy terms by facet, or null for none.</param>
public sealed record CreateSubmissionViewModel(
    string? Title = null,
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
/// A member's draft as they save it (<c>PUT /api/v1/me/submissions/{recipeId}</c>), from the version it was read at.
/// </summary>
/// <remarks>
/// <para>
/// A <c>PUT</c>, with the editors' save's two exceptions and not its third: an omitted <c>ingredientGroups</c> or
/// <c>stepGroups</c> leaves the recipe's grouping, lines and steps exactly as they are, because what an omission
/// would destroy cannot be put back (PC-116); there is no <c>slug</c> to omit. Everything else — the summary, the
/// pictures, the times, the yield, the difficulty, the taxonomy — is cleared by leaving it out.
/// </para>
/// <para>
/// The slug follows the title while the recipe has never been published, and the slug it leaves behind is dropped
/// rather than retired, because nothing could ever have linked to a draft (PC-306). Once published, the title is
/// no longer the author's to change here at all: an edit to a published recipe is a new version for review
/// (RC-11, RP.10.13), and until that exists this route refuses the save.
/// </para>
/// </remarks>
/// <param name="Version">The version the author read, so a save from an older one is refused.</param>
/// <param name="Title">The title.</param>
/// <param name="Summary">The summary, or null to clear it.</param>
/// <param name="HeroPictureAssetId">A ready Media asset id of the author's own, or null to show no hero picture.</param>
/// <param name="GalleryAssetIds">The gallery, in order. Null and empty both clear it.</param>
/// <param name="IngredientGroups">The ingredient groups with their lines. Null leaves the grouping alone.</param>
/// <param name="StepGroups">The step groups with their steps, by the same rules.</param>
/// <param name="Times">Its prep, cook and rest times. Null, or a part left out, clears it.</param>
/// <param name="Yield">What it makes and how many it serves. Null, or a part left out, clears it.</param>
/// <param name="Difficulty">One of <see cref="RecipeDifficulties"/>, or null to clear it.</param>
/// <param name="Taxonomy">Its managed taxonomy terms by facet. Null, or a facet left out, clears them.</param>
public sealed record SaveSubmissionViewModel(
    int Version,
    string? Title = null,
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
/// What sending a submission for moderation takes (<c>POST /api/v1/me/submissions/{recipeId}/submit</c>): the
/// version the author read, so a draft that changed in another tab is not sent on the strength of an older reading.
/// </summary>
/// <param name="Version">The version the recipe was read at.</param>
public sealed record SubmitRecipeViewModel(int Version);

/// <summary>
/// Lines to read as the author types them (<c>POST /api/v1/me/submissions/ingredient-lines/preview</c>): the parse
/// preview the ingredients step shows beside each line, which writes nothing (RP.3.5).
/// </summary>
/// <remarks>
/// The same deterministic parser the save runs (RP.1.8), against the same projection of Catalog's ingredients, so
/// the preview is what the save will store and never a second opinion. A blank line is read as blank rather than
/// refused, because a form sends the line the author is halfway through.
/// </remarks>
/// <param name="Lines">
/// The lines, in order; at most <see cref="SubmissionLimits.MaxPreviewLines"/> of them. Each comes back in the same
/// order, so the page pairs them by index.
/// </param>
public sealed record PreviewIngredientLinesViewModel(IReadOnlyList<string?>? Lines = null);

/// <summary>
/// What the parser made of a line it has only been shown (RP.3.5): the reading, how sure it was and why, and the
/// structure where it may be used.
/// </summary>
/// <remarks>
/// Its own shape rather than a saved line's <see cref="RecipeLineParseServiceModel"/>, which carries a
/// <c>parsedAt</c>: nothing was written, so there is no instant to name, and a preview that answered null there
/// would teach a client that the field is sometimes absent on a saved line too. The fields they share mean the same
/// thing, so a page draws both with one piece of code.
/// </remarks>
/// <param name="Status">One of <c>ParseStatuses</c>; never <c>confirmed</c>, which only a person makes.</param>
/// <param name="Confidence">0–100.</param>
/// <param name="Reasons">The codes that lowered it, from the parser's own closed list.</param>
/// <param name="ParserVersion">The grammar that read it.</param>
/// <param name="Structure">The line in structure, or null while it waits for a person.</param>
public sealed record IngredientLinePreviewParseServiceModel(
    string Status,
    int? Confidence,
    IReadOnlyList<string> Reasons,
    string? ParserVersion,
    RecipeLineStructureServiceModel? Structure);

/// <summary>One line's preview: the text as it was sent and what the parser made of it.</summary>
/// <param name="Text">The line as the author typed it, trimmed; never rewritten.</param>
/// <param name="Parse">The parse.</param>
public sealed record IngredientLinePreviewServiceModel(string Text, IngredientLinePreviewParseServiceModel Parse);

/// <summary>Every line of one preview, in the order they were sent.</summary>
/// <param name="Lines">The previews, one per line asked about.</param>
public sealed record IngredientLinePreviewPageServiceModel(IReadOnlyList<IngredientLinePreviewServiceModel> Lines);

/// <summary>
/// What an account has left to submit (RP.3.5): counted from its own rows, inside its own author filter, and
/// answered to that account only. The restriction's per-account rate limit, until <c>LimitedOperation</c> exists
/// (<c>.claude/rules/backend.md</c>, "Limits"), built the way the AI service's allowance is (PC-307).
/// </summary>
/// <param name="DraftsOpen">How many drafts the account has that it has not sent.</param>
/// <param name="DraftLimit">How many it may have at once.</param>
/// <param name="SentToday">How many it has sent for moderation in the last rolling day.</param>
/// <param name="DailyLimit">How many it may send in a rolling day.</param>
/// <param name="ResetsAt">
/// When the count next falls, in UTC, or null when nothing has been sent in the window. A rolling window, so this
/// is a day after the <em>oldest</em> send still in it and not a day from now: that is the instant at which one more
/// may be sent (PC-307).
/// </param>
public sealed record SubmissionAllowanceServiceModel(
    int DraftsOpen, int DraftLimit, int SentToday, int DailyLimit, DateTimeOffset? ResetsAt);

/// <summary>
/// One of an account's own submissions as its list shows it (<c>GET /api/v1/me/submissions</c>).
/// </summary>
/// <param name="Id">The recipe.</param>
/// <param name="Title">The title, as its author wrote it.</param>
/// <param name="Status">
/// One of <see cref="RecipeStatuses"/>: what the author is waiting on. A refusal and a request for changes are
/// <c>hidden</c> and <c>draft</c>; the words a moderator wrote are Community's and are read from there (PC-305).
/// </param>
/// <param name="Editable">Whether the author may still change it. The server's answer, not the page's reasoning.</param>
/// <param name="HasHeroPicture">Whether it has a hero picture at all; the list does not draw it.</param>
/// <param name="UpdatedAt">When it last changed — for a submitted recipe, when it was sent.</param>
/// <param name="PublishedSlug">The slug its public page is read by, once it has one; null until then.</param>
public sealed record SubmissionSummaryServiceModel(
    Guid Id,
    string Title,
    string Status,
    bool Editable,
    bool HasHeroPicture,
    DateTimeOffset UpdatedAt,
    string? PublishedSlug);

/// <summary>
/// A page of an account's own submissions, newest change first, with what it has left to send.
/// </summary>
/// <param name="Items">The submissions on this page.</param>
/// <param name="NextCursor">The cursor of the next page, or null on the last.</param>
/// <param name="Allowance">What this account has left to submit.</param>
public sealed record SubmissionPageServiceModel(
    IReadOnlyList<SubmissionSummaryServiceModel> Items,
    string? NextCursor,
    SubmissionAllowanceServiceModel Allowance);

/// <summary>
/// One of an account's own submissions, in any state (<c>GET /api/v1/me/submissions/{recipeId}</c>): everything the
/// guided form shows, with the parse beside every ingredient line.
/// </summary>
/// <remarks>
/// Not the editors' model: there is no author id in it, because the one account that may read it is the author; no
/// test-kitchen mark, because only editorial recipes are ever tested (RC-10); no moderator's tag override and no
/// retired slug. Its tags are the public page's — labels computed from the ingredients, never claims (RP.1.9).
/// </remarks>
/// <param name="Id">The recipe.</param>
/// <param name="Title">The title, as its author wrote it.</param>
/// <param name="Summary">The summary, or null.</param>
/// <param name="Status">One of <see cref="RecipeStatuses"/>.</param>
/// <param name="Version">The version to name on the next save.</param>
/// <param name="Editable">
/// Whether the author may still change it. True for a draft and nothing else today: a submitted recipe is with the
/// moderators, and a published one is edited by a new version for review, which RP.10.13 builds (RC-11).
/// <b>Read this field, never the state.</b> When RC-11's versioning lands a published recipe becomes editable, which
/// is a change to the value and not to the shape; a client that hard-coded "published means read-only" would then be
/// wrong, and one that read this flag would not.
/// </param>
/// <param name="Times">Its times with the total worked out, or null when none was entered.</param>
/// <param name="Yield">What it makes and how many it serves, or null.</param>
/// <param name="Difficulty">One of <see cref="RecipeDifficulties"/>, or null.</param>
/// <param name="Taxonomy">Every taxonomy term it has by facet, retired ones marked so the author can replace them.</param>
/// <param name="HeroPicture">The hero picture, or null.</param>
/// <param name="Gallery">The gallery, in order.</param>
/// <param name="IngredientGroups">Its ingredient groups with their lines and parses, in order; never empty.</param>
/// <param name="StepGroups">Its step groups with their steps, in order; never empty.</param>
/// <param name="Tags">Its diet tags and allergen flags as a visitor would be shown them (RP.1.9).</param>
/// <param name="PublishedSlug">The slug its public page is read by, once it has one; null until then.</param>
/// <param name="CreatedAt">When it was started.</param>
/// <param name="UpdatedAt">When it last changed.</param>
/// <param name="PublishedAt">When it became public, or null.</param>
/// <param name="Warnings">What this write cost the author, having done it anyway; empty on a read (PC-118).</param>
public sealed record SubmissionServiceModel(
    Guid Id,
    string Title,
    string? Summary,
    string Status,
    int Version,
    bool Editable,
    RecipeTimesServiceModel? Times,
    RecipeYieldServiceModel? Yield,
    string? Difficulty,
    AdminRecipeTaxonomyServiceModel Taxonomy,
    RecipePictureServiceModel? HeroPicture,
    IReadOnlyList<RecipePictureServiceModel> Gallery,
    IReadOnlyList<AdminRecipeIngredientGroupServiceModel> IngredientGroups,
    IReadOnlyList<AdminRecipeStepGroupServiceModel> StepGroups,
    RecipeTagsServiceModel Tags,
    string? PublishedSlug,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? PublishedAt,
    IReadOnlyList<RecipeWarningServiceModel> Warnings);

/// <summary>
/// The sizes a submission is held to (RP.3.5). The two allowance figures are configuration
/// (<see cref="SubmissionOptions"/>); these are the shapes of the request itself.
/// </summary>
public static class SubmissionLimits
{
    /// <summary>How many submissions a page of the author's list holds by default.</summary>
    public const int DefaultPageSize = 20;

    /// <summary>The largest page of the author's list.</summary>
    public const int MaxPageSize = 100;

    /// <summary>
    /// How many lines one parse preview may ask about. A form previews the step it is on, not a cookbook, and the
    /// preview reads the ingredient projection once for the whole set.
    /// </summary>
    public const int MaxPreviewLines = 100;
}

/// <summary>
/// Recipes' stable error codes for a member's own submissions (<c>.claude/rules/api-contract.md</c>, "Shapes").
/// A submission the caller did not write, and one that does not exist, answer <see cref="RecipeErrorCodes.RecipeNotFound"/>
/// alike: the same answer either way, so no route tells an inaccessible recipe from a missing one.
/// </summary>
public static class SubmissionErrorCodes
{
    /// <summary>
    /// The recipe is in a state its author cannot change: with the moderators, public, or taken down. Reading it
    /// again is what tells the author where it has got to, so this advises a re-read.
    /// </summary>
    [RetryAdvice(ProblemRetry.Reread)]
    public const string NotEditable = "recipes.submission.not_editable.conflict";

    /// <summary>
    /// The recipe is in a state it cannot be sent from: already sent, already public, or taken down. A draft is the
    /// one state a submission is sent from.
    /// </summary>
    [RetryAdvice(ProblemRetry.Reread)]
    public const string NotSubmittable = "recipes.submission.not_submittable.conflict";

    /// <summary>
    /// A recipe with no ingredients, or with no method, is not sent for moderation: there would be nothing for a
    /// moderator to judge and nothing for a cook to make. Said under the field it is about, so the form reveals the
    /// step that is short.
    /// </summary>
    public const string Incomplete = "recipes.submission.incomplete.unprocessable";

    /// <summary>
    /// The account has sent as many recipes in the last day as it may. A <c>429</c> carrying the caller's own
    /// figures and nobody else's (<c>.claude/rules/backend.md</c>, "Limits"), and a rolling window, so waiting is
    /// the thing that cures it — which is what <c>later</c> says.
    /// </summary>
    public const string AllowanceExhausted = "recipes.submission.allowance.exhausted";

    /// <summary>
    /// The account has as many drafts started and unsent as PantryCooks keeps for one account.
    /// </summary>
    /// <remarks>
    /// Deliberately <b>not</b> an <c>.exhausted</c> 429: nothing about this passes with time, because a draft only
    /// leaves the count by being sent. Saying "try later" would be telling a cook to wait for something that will
    /// never happen. The answer carries the caller's own figures and says what to do instead — finish or send one.
    /// </remarks>
    public const string TooManyDrafts = "recipes.submission.drafts.unprocessable";

    /// <summary>
    /// Two writers took the slug the server guessed from the title at the same instant. Nothing was written and the
    /// author chose nothing, so there is nothing for them to fix: the same request again picks the next free slug,
    /// which is what <c>same</c> says. Never shown as a stale copy, which would say the recipe changed when it did
    /// not.
    /// </summary>
    [RetryAdvice(ProblemRetry.Same)]
    public const string SlugRaceLost = "recipes.submission.slug_race.conflict";
}

/// <summary>
/// How many recipes one account may have in hand and may send in a day (RP.3.5, the restriction's per-account rate
/// limit). Configuration, never a literal at a call site; counted from the account's own rows rather than held in a
/// counter, so a restart cannot forget it (<c>.claude/rules/backend.md</c>, "Limits").
/// </summary>
public sealed class SubmissionOptions
{
    public const string Section = "Submissions";

    /// <summary>
    /// How many drafts an account may have that it has not sent. A cook writes one recipe at a time; this is a
    /// bound on how much unsent work one account can pile up, not a quota on cooking.
    /// </summary>
    public int MaxOpenDrafts { get; set; } = 20;

    /// <summary>How many recipes an account may send for moderation in a rolling day.</summary>
    public int MaxSubmissionsADay { get; set; } = 10;
}

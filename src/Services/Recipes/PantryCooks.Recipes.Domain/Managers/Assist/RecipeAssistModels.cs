using PantryCooks.Ai.Contracts;
using PantryCooks.BuildingBlocks.Problems;

namespace PantryCooks.Recipes.Domain.Managers.Assist;

/// <summary>
/// The three pieces of help a member may ask for about their own draft (AI-04, RP.3.6), named by the AI task kind
/// that produces each.
/// </summary>
/// <remarks>
/// The AI service's published vocabulary rather than a second set of words: the kind Recipes stores a proposal under
/// is the kind it asked for, so an answer and the row it belongs to cannot be filed under different names.
/// </remarks>
public static class RecipeAssistKinds
{
    /// <summary>Taxonomy terms the recipe would be browsed by.</summary>
    public const string Tags = AiTaskKinds.RecipeTags;

    /// <summary>Which canonical ingredient each unread line names.</summary>
    public const string Lines = AiTaskKinds.RecipeLineParse;

    /// <summary>What each ingredient line contributes, for Recipes to total per serving.</summary>
    public const string Nutrition = AiTaskKinds.RecipeNutrition;

    /// <summary>All three, in the order the review step shows them.</summary>
    public static IReadOnlyList<string> All { get; } = [Tags, Lines, Nutrition];

    /// <summary>Whether <paramref name="kind"/> is one of the three.</summary>
    public static bool IsKnown(string? kind) => kind is not null && All.Contains(kind, StringComparer.Ordinal);
}

/// <summary>
/// Recipes' own reasons there is no proposal (AI-04, RP.3.6), beside the AI service's <c>ai.*</c> codes.
/// </summary>
/// <remarks>
/// These are the asks Recipes does not make, because making them would spend a cook's allowance on a question with
/// no content in it. Each is said to the author in words the page prints, so the answer is "here is what to do" and
/// not a blank panel.
/// </remarks>
public static class RecipeAssistReasons
{
    /// <summary>No line of the recipe is waiting to be read, so there is nothing to propose a reading for.</summary>
    public const string NoLinesNeedReading = "recipes.assist.no_lines_need_reading";

    /// <summary>The author has not said how many the recipe serves, so nothing can be worked out per serving.</summary>
    public const string ServingsMissing = "recipes.assist.servings_missing";

    /// <summary>There is no taxonomy to choose from, which is a deployment with an empty projection.</summary>
    public const string NoTermsOffered = "recipes.assist.no_terms_offered";
}

/// <summary>
/// Recipes' stable error codes for a member's AI help (<c>.claude/rules/api-contract.md</c>, "Shapes").
/// </summary>
public static class RecipeAssistErrorCodes
{
    /// <summary>
    /// The recipe is in a state its author cannot change, so there is nothing to propose changes to. Reading it
    /// again is how the page learns where it has got to.
    /// </summary>
    [RetryAdvice(ProblemRetry.Reread)]
    public const string NotEditable = "recipes.assist.not_editable.conflict";

    /// <summary>
    /// This deployment does not read recipes over. Nothing passes with time and there is nothing the author can
    /// change, so no retry is advised: the server also answers <c>askable: false</c>, which is why no page offers the
    /// button that would reach this.
    /// </summary>
    [RetryAdvice(ProblemRetry.None)]
    public const string NotOffered = "recipes.assist.not_offered.conflict";

    /// <summary>
    /// There is already an unanswered ask for this recipe. Asking again while one is in flight would spend the
    /// allowance twice for one answer, so the answer is the proposal as it stands.
    /// </summary>
    [RetryAdvice(ProblemRetry.Reread)]
    public const string AlreadyAsked = "recipes.assist.already_asked.conflict";

    /// <summary>
    /// There is nothing to accept: the proposal was never answered, was answered with nothing, or has been decided
    /// already.
    /// </summary>
    [RetryAdvice(ProblemRetry.Reread)]
    public const string NothingToAccept = "recipes.assist.nothing_to_accept.conflict";

    /// <summary>
    /// The account has asked for as much help in the last day as PantryCooks gives one account. A <c>429</c>
    /// carrying the caller's own figures and nobody else's, over a rolling window, so waiting is what cures it.
    /// </summary>
    public const string AllowanceExhausted = "recipes.assist.allowance.exhausted";
}

/// <summary>
/// How much AI help one account may ask for (AI-04, RP.3.6). Configuration, never a literal at a call site, counted
/// from the account's own rows (<c>.claude/rules/backend.md</c>, "Limits").
/// </summary>
/// <remarks>
/// <b>A second limit over the AI service's own.</b> The allowance in the <c>ai</c> schema is what a run is metered
/// against and is never removed; this is what stops one account turning a guided form into a loop of asks before
/// that allowance notices. <see cref="Enabled"/> off stops the asks being written at all, which is what a deployment
/// with no model in its submission path sets.
/// </remarks>
public sealed class RecipeAssistOptions
{
    public const string Section = "Submissions:Assist";

    /// <summary>
    /// Whether a member may ask for their draft to be read over.
    /// </summary>
    /// <remarks>
    /// On by default, and the AI service's own switches decide whether anything comes back: a host with
    /// <c>Models:AzureOpenAi</c> off answers that the provider is not configured, which Recipes records as
    /// <c>unavailable</c> rather than as "nothing to suggest" (<c>.claude/rules/aspire.md</c>).
    /// </remarks>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// How many times an account may ask for help in a rolling day, counting every kind. Three asks about each of a
    /// few recipes is a cook using the feature; forty is a loop.
    /// </summary>
    public int MaxAsksADay { get; set; } = 30;
}

/// <summary>
/// What a model proposed about one of a member's own drafts, as the guided form's review step reads it (AI-04,
/// RP.3.6).
/// </summary>
/// <remarks>
/// <para>
/// <b>The label and its provenance line are the server's</b>, so no page invents either
/// (<c>.claude/rules/ai.md</c>, "Output lifecycle and labeling"): the page draws <c>pc-generated</c> from
/// <see cref="GeneratedKind"/> and the line beneath it from <see cref="Provenance"/>.
/// </para>
/// <para>
/// <see cref="OfCurrentVersion"/> is the server's answer to "was this read of what the recipe says now", so the page
/// reasons about no versions of its own.
/// </para>
/// </remarks>
/// <param name="Kind">One of <see cref="RecipeAssistKinds"/>.</param>
/// <param name="State">One of <c>RecipeAssistStates</c>.</param>
/// <param name="GeneratedKind">
/// Which words the generated label uses — <c>read</c> for all three, because a model read the recipe and reported on
/// it. Null while nothing has been answered.
/// </param>
/// <param name="Provenance">The line under the label: what answered and from which prompt version. Null likewise.</param>
/// <param name="OfCurrentVersion">Whether it was read of the recipe as it stands, rather than of an older reading.</param>
/// <param name="Reason">
/// Why there is nothing, in words the page prints — a stable code, never a provider's words and never a fragment of
/// a prompt or an answer. Null when there is something.
/// </param>
/// <param name="AnsweredAt">When the answer arrived, or null.</param>
/// <param name="Tags">The terms proposed, where the kind is <c>recipe.tags</c>; empty otherwise.</param>
/// <param name="Lines">The line readings proposed, where the kind is <c>recipe.line-parse</c>; empty otherwise.</param>
/// <param name="Nutrition">The estimate, where the kind is <c>recipe.nutrition</c>; null otherwise.</param>
public sealed record RecipeAssistProposalServiceModel(
    string Kind,
    string State,
    string? GeneratedKind,
    string? Provenance,
    bool OfCurrentVersion,
    string? Reason,
    DateTimeOffset? AnsweredAt,
    IReadOnlyList<RecipeAssistTagServiceModel> Tags,
    IReadOnlyList<RecipeAssistLineServiceModel> Lines,
    RecipeAssistNutritionServiceModel? Nutrition);

/// <summary>One proposed taxonomy term, in the words a cook reads.</summary>
/// <param name="Facet">The facet it belongs to, as the tags step names them.</param>
/// <param name="Key">The term's key, which is what accepting it writes.</param>
/// <param name="Name">Its words in the reading locale.</param>
/// <param name="Offered">
/// Whether it is still a term the recipe may be given. False for one Catalog has retired since: shown so the author
/// is not left wondering where a suggestion went, and not written by an accept (PC-131).
/// </param>
public sealed record RecipeAssistTagServiceModel(string Facet, string Key, string Name, bool Offered);

/// <summary>One proposed reading of an ingredient line.</summary>
/// <param name="IngredientLineId">The line it is a reading of.</param>
/// <param name="Text">That line as its author wrote it, so the page shows the two side by side.</param>
/// <param name="IngredientKey">Catalog's key for the ingredient proposed.</param>
/// <param name="IngredientName">Its words in the reading locale.</param>
/// <param name="StillNeedsReading">
/// Whether the line is still one the parser was unsure of. False for a line whose text has changed since, or that a
/// person has settled: the proposal is of the older reading, and accepting it would confirm a reading of words that
/// are no longer there.
/// </param>
public sealed record RecipeAssistLineServiceModel(
    Guid IngredientLineId,
    string Text,
    string IngredientKey,
    string IngredientName,
    bool StillNeedsReading);

/// <summary>
/// The nutrition estimate, totalled by the server and labeled an estimate (AI-04, RP.3.6).
/// </summary>
/// <remarks>
/// <para>
/// <b>Every figure here is the server's arithmetic.</b> The model estimated one line at a time; these are the known
/// lines added up and divided by the serving count the recipe's author entered, worked out on every read and stored
/// nowhere. The browser does no domain arithmetic (<c>.claude/rules/frontend.md</c>) and nor does a model
/// (<c>.claude/rules/ai.md</c>).
/// </para>
/// <para>
/// <see cref="LinesUnknown"/> is why the figures are never presented as complete: missing data is shown as missing
/// and never as zero (<c>.claude/rules/recipes.md</c>), so a cook reads "3 of 11 lines could not be read" beside the
/// total rather than a figure that looks whole.
/// </para>
/// </remarks>
/// <param name="Servings">The serving count the total was divided by.</param>
/// <param name="LinesEstimated">How many of the recipe's lines went into it.</param>
/// <param name="LinesUnknown">How many could not be read, and are therefore in no figure here.</param>
/// <param name="KcalPerServing">Estimated energy a serving, rounded to the nearest whole kilocalorie.</param>
/// <param name="ProteinGramsPerServing">Estimated protein a serving, to the nearest whole gram.</param>
/// <param name="FatGramsPerServing">Estimated fat a serving.</param>
/// <param name="CarbohydrateGramsPerServing">Estimated carbohydrate a serving.</param>
public sealed record RecipeAssistNutritionServiceModel(
    int Servings,
    int LinesEstimated,
    int LinesUnknown,
    int KcalPerServing,
    int ProteinGramsPerServing,
    int FatGramsPerServing,
    int CarbohydrateGramsPerServing);

/// <summary>
/// Every piece of help about one draft, with what its author has left to ask for (AI-04, RP.3.6).
/// </summary>
/// <param name="RecipeId">The draft.</param>
/// <param name="Version">The recipe's version, which is what a proposal is "of the current reading" against.</param>
/// <param name="Askable">
/// Whether the author may ask for help at all: false for a recipe they can no longer change, and false where the
/// deployment has the feature off. The server's answer, so no page reasons about states.
/// </param>
/// <param name="AsksToday">How many times this account has asked in the last rolling day.</param>
/// <param name="AskLimit">How many it may ask in one.</param>
/// <param name="Proposals">The three, in <see cref="RecipeAssistKinds.All"/>'s order; never fewer.</param>
public sealed record RecipeAssistServiceModel(
    Guid RecipeId,
    int Version,
    bool Askable,
    int AsksToday,
    int AskLimit,
    IReadOnlyList<RecipeAssistProposalServiceModel> Proposals);

/// <summary>
/// What asking for help takes (<c>POST /api/v1/me/submissions/{recipeId}/ai-help</c>): the version its author read,
/// so help is never asked for about a draft that has changed in another tab.
/// </summary>
/// <param name="Version">The version the recipe was read at.</param>
public sealed record AskRecipeAssistViewModel(int Version);

/// <summary>
/// What accepting one proposal takes
/// (<c>POST /api/v1/me/submissions/{recipeId}/ai-help/{kind}/accept</c>).
/// </summary>
/// <remarks>
/// The version as well, because accepting writes the recipe: a proposal accepted onto a reading its author has since
/// changed would put terms or a confirmed parse onto words they no longer wrote.
/// </remarks>
/// <param name="Version">The version the recipe was read at.</param>
public sealed record AcceptRecipeAssistViewModel(int Version);

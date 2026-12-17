using PantryCooks.BuildingBlocks.Problems;

namespace PantryCooks.Community.Domain.Managers.Moderation;

/// <summary>What a moderator sends to decide one item (<c>POST .../items/{id}/decisions</c>).</summary>
/// <param name="Version">The item's version as the moderator read it. A decision from an older one is refused.</param>
/// <param name="Decision">One of <c>ModerationDecisions</c>.</param>
/// <param name="Reason">
/// Why, in the moderator's own words. Required of a refusal and of a request for changes — the author is shown it,
/// and a refusal with no words is one nobody can answer. Optional of an approval (PC-258).
/// </param>
public sealed record DecideModerationItemViewModel(int? Version, string? Decision, string? Reason);

/// <summary>One decision in an item's history, oldest first.</summary>
/// <param name="Decision">One of <c>ModerationDecisions</c>.</param>
/// <param name="Reason">The moderator's words, or null.</param>
/// <param name="DecidedByAccountId">The moderator, or null once their account has been deleted.</param>
/// <param name="DecidedAt">When it was taken.</param>
public sealed record ModerationDecisionServiceModel(
    string Decision, string? Reason, Guid? DecidedByAccountId, DateTimeOffset DecidedAt);

/// <summary>
/// One row of the queue. What the moderator needs to recognise the item and nothing of the thing itself: the subject
/// is read from the service that owns it (PC-259).
/// </summary>
/// <param name="Id">Community's id for the item.</param>
/// <param name="Kind">One of <c>ModerationKinds</c>.</param>
/// <param name="SubjectService">The service that owns the thing judged.</param>
/// <param name="SubjectId">That service's id for it.</param>
/// <param name="SubjectVersion">The version submitted.</param>
/// <param name="Title">Its title as the author wrote it.</param>
/// <param name="AuthorAccountId">Who wrote it, or null once that account has been deleted.</param>
/// <param name="SubmittedAt">When its own service said it was submitted.</param>
/// <param name="QueuedAt">When it last entered the queue.</param>
/// <param name="State">One of <see cref="ModerationStates"/>.</param>
/// <param name="Decision">The decision in force, or null while it waits.</param>
/// <param name="Reason">The moderator's words for that decision, or null.</param>
/// <param name="DecidedByAccountId">The moderator, or null.</param>
/// <param name="DecidedAt">When it was decided, or null.</param>
/// <param name="Version">What the next decision names.</param>
/// <param name="DuplicateOfItemId">
/// An earlier item with the same reduced title from another author, or null. Community's own comparison, never a
/// model's.
/// </param>
/// <param name="Score">What a model found in it, or null where none was ever asked for.</param>
/// <param name="ReportCount">
/// How many people have reported this reading of the thing (CM-13, RP.3.10). A report reopens an item a moderator
/// had passed, and this is what says so on the row.
/// </param>
public sealed record ModerationItemServiceModel(
    Guid Id,
    string Kind,
    string SubjectService,
    Guid SubjectId,
    int SubjectVersion,
    string Title,
    Guid? AuthorAccountId,
    DateTimeOffset SubmittedAt,
    DateTimeOffset QueuedAt,
    string State,
    string? Decision,
    string? Reason,
    Guid? DecidedByAccountId,
    DateTimeOffset? DecidedAt,
    int Version,
    Guid? DuplicateOfItemId,
    ModerationScoreServiceModel? Score,
    int ReportCount = 0);

/// <summary>
/// What a model found in one item (AI-07, RP.3.4), as a moderator reads it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Advice, and the page says so.</b> <see cref="GeneratedKind"/> and <see cref="Provenance"/> are the words the
/// label and its line are drawn from, decided here rather than by the page, so no surface invents how plainly a
/// moderator is told a model was involved (<c>.claude/rules/ai.md</c>, "Output lifecycle and labeling").
/// </para>
/// <para>
/// A score never moves an item. The only thing that does is <c>POST .../decisions</c>, which reads none of this.
/// </para>
/// </remarks>
/// <param name="State">One of <see cref="ModerationScoreStates"/>.</param>
/// <param name="Spam">0 to 100, or null until it is scored.</param>
/// <param name="Toxicity">0 to 100, or null until it is scored.</param>
/// <param name="Risk">The greater of the two, worked out by the server, or null.</param>
/// <param name="Flags">The reasons the model named, in the published list's own order.</param>
/// <param name="Note">One sentence for the moderator, or null.</param>
/// <param name="FailureReason">A stable <c>ai.*</c> code when the state is <c>unavailable</c>.</param>
/// <param name="GeneratedKind">
/// Which words <c>pc-generated-label</c> uses: <c>read</c>, because a model read the item and reported on it.
/// </param>
/// <param name="Provenance">The line under the label — the model and the prompt version — or null.</param>
/// <param name="ScoredAt">When the answer was accepted, or null.</param>
public sealed record ModerationScoreServiceModel(
    string State,
    int? Spam,
    int? Toxicity,
    int? Risk,
    IReadOnlyList<string> Flags,
    string? Note,
    string? FailureReason,
    string? GeneratedKind,
    string? Provenance,
    DateTimeOffset? ScoredAt);

/// <summary>One item with every decision ever taken on it.</summary>
/// <param name="Item">The queue's row.</param>
/// <param name="Decisions">Every decision ever taken on it, oldest first.</param>
/// <param name="Review">
/// The whole of a review's words, for an item that is one of Community's own reviews (CM-03, RP.3.7); null for
/// anything else. Community owns a review, so it reads one without calling another service — what PC-259 forbids is
/// Community reading another service's content, and approving words nobody could read would be a rubber stamp.
/// </param>
/// <param name="MadeIt">A check-in's note and every photograph of the reading being judged (CM-04, RP.3.8).</param>
/// <param name="Profile">A profile's handle, name, bio and picture (CM-08, RP.3.9).</param>
/// <param name="Reports">
/// What members said is wrong with it, newest first, and empty for an item nobody has reported (CM-13, RP.3.10). Each
/// is a category from the published list, the reporter's own words, and who reported it — one account reporting
/// everything is the thing a queue cannot see without that last part.
/// </param>
public sealed record ModerationItemDetailServiceModel(
    ModerationItemServiceModel Item,
    IReadOnlyList<ModerationDecisionServiceModel> Decisions,
    ModerationReviewServiceModel? Review = null,
    ModerationMadeItServiceModel? MadeIt = null,
    ModerationProfileServiceModel? Profile = null,
    IReadOnlyList<Reports.ModerationReportServiceModel>? Reports = null);

/// <summary>
/// A queued profile as a moderator reads it (CM-08, RP.3.9): the handle, the name, the whole of the bio and the
/// picture, which together are the whole of what the decision is about.
/// </summary>
/// <remarks>
/// <para>
/// A decision here decides whether a stranger may read this name and see this face, so a moderator who could see
/// neither would be rubber-stamping, exactly as they would for a check-in's photograph (PC-339). Community owns the
/// profile and the projection the picture is drawn from, so this is a read of its own store and no call to anybody.
/// </para>
/// <para>
/// Untrusted text and untrusted pixels, wherever they are read: a display name and a bio are a stranger's words, on
/// a moderator's screen and in a prompt alike (<c>.claude/rules/ai.md</c>, "Grounding").
/// </para>
/// </remarks>
/// <param name="Handle">The address the profile would be read at.</param>
/// <param name="DisplayName">The name being judged.</param>
/// <param name="Bio">The sentence under it, in full, or null.</param>
/// <param name="ContentState">Where the card is: one of <c>ProfileContentStates</c>.</param>
/// <param name="Picture">The picture being judged, drawn as any other, or null.</param>
public sealed record ModerationProfileServiceModel(
    string Handle,
    string DisplayName,
    string? Bio,
    string ContentState,
    MadeIts.MadeItPictureServiceModel? Picture);

/// <summary>
/// A queued check-in as a moderator reads it (CM-04, RP.3.8): the note in full and every photograph of the reading
/// being judged, drawn from Community's own projection of Media's ready pictures.
/// </summary>
/// <remarks>
/// <para>
/// "Photos go through moderation" cannot mean anything unless the moderator sees them, so the pictures are here and
/// the page draws them. Community owns the check-in and the projection, so this is a read of its own store and no
/// call to anybody — what PC-259 forbids is Community reading another service's content.
/// </para>
/// <para>
/// Untrusted text and untrusted pixels, wherever they are read: the note is a stranger's words, on a moderator's
/// screen and in a prompt alike, and the alt text beside a picture is the uploader's
/// (<c>.claude/rules/ai.md</c>, "Grounding").
/// </para>
/// </remarks>
/// <param name="Note">The note, in full, or null for a check-in that shows photographs alone.</param>
/// <param name="ContentState">Where the content is: one of <c>MadeItContentStates</c>.</param>
/// <param name="MadeOn">The day the cook says they made it.</param>
/// <param name="RecipeId">The recipe made.</param>
/// <param name="RecipeTitle">Its title, from Community's copy, or null where the copy has not caught up.</param>
/// <param name="RecipeSlug">Its slug, so the page links to it; null likewise.</param>
/// <param name="Photos">Every photograph this reading names, drawn as the gallery would draw them.</param>
public sealed record ModerationMadeItServiceModel(
    string? Note,
    string ContentState,
    DateOnly MadeOn,
    Guid RecipeId,
    string? RecipeTitle,
    string? RecipeSlug,
    IReadOnlyList<MadeIts.MadeItPictureServiceModel> Photos);

/// <summary>
/// A queued review as a moderator reads it (CM-03, RP.3.7): the rating it was written with, the words in full, and
/// the recipe it is about.
/// </summary>
/// <remarks>
/// Untrusted text, wherever it is read — a review's words are a stranger's, on a moderator's screen and in a prompt
/// alike (<c>.claude/rules/ai.md</c>, "Grounding").
/// </remarks>
/// <param name="Stars">One to five, as the author gave them. The stars are already in the recipe's average: a
/// number has nothing in it for a moderator to judge, and this decision is about the words.</param>
/// <param name="Body">The words, in full.</param>
/// <param name="BodyState">Where they are: one of <c>ReviewBodyStates</c>.</param>
/// <param name="RecipeId">The recipe rated.</param>
/// <param name="RecipeTitle">Its title, from Community's copy, or null where the copy has not caught up.</param>
/// <param name="RecipeSlug">Its slug, so the page links to it; null likewise.</param>
public sealed record ModerationReviewServiceModel(
    int Stars, string Body, string BodyState, Guid RecipeId, string? RecipeTitle, string? RecipeSlug);

/// <summary>
/// A page of the queue, oldest first, with how many are waiting altogether — the figure the page's heading reads, and
/// never one the browser works out from the rows it happens to hold.
/// </summary>
/// <param name="Items">The rows on this page.</param>
/// <param name="NextCursor">What to ask for the next page, or null on the last.</param>
/// <param name="WaitingCount">How many items are waiting for a moderator, whatever this page shows.</param>
public sealed record ModerationQueueServiceModel(
    IReadOnlyList<ModerationItemServiceModel> Items, string? NextCursor, int WaitingCount);

/// <summary>
/// The services the queue holds things from, as each names itself. A service named here when its own prompt gives the
/// queue a producer for it; an author's read is held to this list so a client's typo is said rather than answered with
/// an empty page.
/// </summary>
/// <remarks>
/// Two: Recipes, whose submitted recipes RP.3.2's intake queues, and Community itself, whose reviews carry words a
/// person passes before anyone reads them (CM-03, RP.3.7), whose check-ins carry a note and photographs (CM-04,
/// RP.3.8) and whose profiles carry a name, a sentence and a face (CM-08, RP.3.9). Community's own are not queued by
/// an event — a service that owns the thing writes the item in the same transaction as the thing, and the event is
/// what another service has instead (<c>.claude/rules/community.md</c>, "Moderation").
/// </remarks>
public static class ModerationSubjectServices
{
    public const string Recipes = "recipes";

    /// <summary>Community's own: a review's words (RP.3.7).</summary>
    public const string Community = Contracts.CommunityService.Name;

    public static IReadOnlyList<string> All { get; } = [Recipes, Community];
}

/// <summary>
/// One decision an author reads about their own submission (CM-01, RP.3.5): what was decided, why, and when.
/// </summary>
/// <remarks>
/// <b>Not the moderators' model.</b> There is no moderator on it: an author is shown the decision and its reason,
/// never who took it, because the platform decided and a person should not be answerable to the author of what they
/// refused. There is no model's score on it either — what a model read in an item is advice to a moderator, not a
/// report to the author (PC-305).
/// </remarks>
/// <param name="Decision">One of <c>ModerationDecisions</c>.</param>
/// <param name="Reason">
/// The moderator's own words. Always present for a refusal and for a request for changes, which are refused without
/// one (PC-258); null for an approval, which needs none.
/// </param>
/// <param name="DecidedAt">When it was taken.</param>
public sealed record AuthorModerationDecisionServiceModel(string Decision, string? Reason, DateTimeOffset DecidedAt);

/// <summary>
/// What moderation has decided about one thing this account submitted (CM-01, RP.3.5): the state it is in, the
/// decision in force, and every decision ever taken on it, oldest first.
/// </summary>
/// <remarks>
/// Community answers the words; the thing itself is its own service's — a recipe's state, its content and whether
/// its author may still change it come from Recipes (<c>/api/v1/me/submissions</c>), and Community makes no call to
/// read them (PC-259). The author's page reads both and shows one thing.
/// </remarks>
/// <param name="Kind">One of <c>ModerationKinds</c>: what sort of thing was judged.</param>
/// <param name="SubjectService">The service that owns it, as that service names itself (<c>recipes</c>).</param>
/// <param name="SubjectId">That service's id for it, which is what the author's page matches on.</param>
/// <param name="SubjectVersion">The version that was judged.</param>
/// <param name="State">One of <see cref="ModerationStates"/>.</param>
/// <param name="Decision">The decision in force, or null while it is still waiting.</param>
/// <param name="Reason">The words for that decision, or null.</param>
/// <param name="QueuedAt">When it last entered the queue.</param>
/// <param name="DecidedAt">When it was decided, or null while it waits.</param>
/// <param name="Decisions">Every decision ever taken on it, oldest first; empty while it waits.</param>
public sealed record AuthorModerationItemServiceModel(
    string Kind,
    string SubjectService,
    Guid SubjectId,
    int SubjectVersion,
    string State,
    string? Decision,
    string? Reason,
    DateTimeOffset QueuedAt,
    DateTimeOffset? DecidedAt,
    IReadOnlyList<AuthorModerationDecisionServiceModel> Decisions);

/// <summary>A page of what moderation has decided about this account's own submissions, newest first.</summary>
/// <param name="Items">The rows on this page.</param>
/// <param name="NextCursor">What to ask for the next page, or null on the last.</param>
public sealed record AuthorModerationPageServiceModel(
    IReadOnlyList<AuthorModerationItemServiceModel> Items, string? NextCursor);

/// <summary>
/// How a page of the queue is ordered (AI-07, RP.3.4).
/// </summary>
/// <remarks>
/// <c>queued</c> stays the default. AI scoring orders the queue <em>when a moderator asks it to</em>: silently
/// reordering a shipped list would bury the oldest submissions behind whatever a model happened to find alarming,
/// and the queue's promise is that nothing waits for ever.
/// </remarks>
public static class ModerationQueueSorts
{
    /// <summary>Oldest first, by when it last entered the queue. The default.</summary>
    public const string Queued = "queued";

    /// <summary>Riskiest first, by the server's one figure; an unscored item comes after every scored one.</summary>
    public const string Risk = "risk";

    public static IReadOnlyList<string> All { get; } = [Queued, Risk];
}

/// <summary>Community's stable error codes (<c>.claude/rules/api-contract.md</c>, "Shapes").</summary>
public static class CommunityErrorCodes
{
    /// <summary>The queue was asked for in a way it cannot answer: an unknown state, kind or limit.</summary>
    public const string QueueInvalid = "community.moderation.invalid";

    /// <summary>The cursor is not one this route wrote.</summary>
    public const string CursorInvalid = "community.moderation.cursor.invalid";

    /// <summary>No item has that id.</summary>
    public const string ItemNotFound = "community.moderation-item.not_found";

    /// <summary>The decision itself is not one that can be taken: an unknown verb, or a reason that is missing.</summary>
    public const string DecisionInvalid = "community.moderation-item.decision.invalid";

    /// <summary>
    /// The decision was made from a version that is no longer the item's: another moderator decided first, or the
    /// author resubmitted. Nothing was written; read the item again.
    /// </summary>
    [RetryAdvice(ProblemRetry.Reread)]
    public const string Stale = "community.moderation-item.stale.conflict";

    /// <summary>
    /// The item has already been decided. A state conflict: an item is judged once per time it is queued, and the
    /// decision in force is answered by reading it.
    /// </summary>
    public const string AlreadyDecided = "community.moderation-item.decided.conflict";

    /// <summary>
    /// The rating itself is not one that can be written: stars outside one to five, words too long or too short, or
    /// a page asked for in a way the route cannot answer (CM-03, RP.3.7).
    /// </summary>
    public const string ReviewInvalid = "community.review.invalid";

    /// <summary>
    /// There is no public recipe with that id. The same answer for a recipe that does not exist, one that was never
    /// published, a draft, a private copy and one that has been taken down: a rating must never tell a stranger which
    /// (<c>.claude/rules/api-contract.md</c>, "Shapes").
    /// </summary>
    public const string ReviewRecipeNotFound = "community.review.recipe.not_found";

    /// <summary>
    /// The account has sent as many reviews today as PantryCooks takes from one account. The answer carries the
    /// caller's own figures and nobody else's.
    /// </summary>
    public const string ReviewTooMany = "community.review.too_many.unprocessable";

    /// <summary>
    /// The check-in itself is not one that can be written: a note too long or too short, too many photographs, the
    /// same photograph twice, or a page asked for in a way the route cannot answer (CM-04, RP.3.8).
    /// </summary>
    public const string MadeItInvalid = "community.made-it.invalid";

    /// <summary>
    /// There is no public recipe with that id. The same answer for a recipe that does not exist, one that was never
    /// published, a draft, a private copy and one that has been taken down: a check-in must never tell a stranger
    /// which (<c>.claude/rules/api-contract.md</c>, "Shapes").
    /// </summary>
    public const string MadeItRecipeNotFound = "community.made-it.recipe.not_found";

    /// <summary>
    /// One of the photographs is not one this account uploaded and PantryCooks has finished. The same words whether
    /// the picture is someone else's, was never there, or is still being rendered: a route that told those apart
    /// would say whose pictures exist (PC-310's rule, applied here). Waiting and asking again is the only thing a
    /// caller can usefully do, which is what <c>later</c> says; it is not a promise that the picture will arrive.
    /// </summary>
    [RetryAdvice(ProblemRetry.Later)]
    public const string MadeItPictureNotReady = "community.made-it.picture_not_ready.conflict";

    /// <summary>
    /// The account has checked in with something to show as many times today as PantryCooks takes from one account.
    /// The answer carries the caller's own figures and nobody else's.
    /// </summary>
    public const string MadeItTooMany = "community.made-it.too_many.unprocessable";

    /// <summary>
    /// The profile itself is not one that can be written: a name too long or too short, a bio too long, a handle
    /// made of characters a handle is not, or a page asked for in a way the route cannot answer (CM-08, RP.3.9).
    /// </summary>
    public const string ProfileInvalid = "community.profile.invalid";

    /// <summary>
    /// There is no public profile with that handle. The same answer for a handle nobody has taken, one whose profile
    /// is waiting for a moderator, one a moderator refused and one whose account has been deleted: a route that told
    /// them apart would say which handles exist, and whose profile had been turned down
    /// (<c>.claude/rules/api-contract.md</c>, "Shapes").
    /// </summary>
    public const string ProfileNotFound = "community.profile.not_found";

    /// <summary>
    /// Another account already has that handle. A state conflict, and re-reading says nothing useful: the caller
    /// chooses a different one and sends the same request again.
    /// </summary>
    [RetryAdvice(ProblemRetry.Same)]
    public const string ProfileHandleTaken = "community.profile.handle_taken.conflict";

    /// <summary>
    /// A handle was sent that is not the one this profile already has. It is chosen once and fixed afterwards (the
    /// owner's decision for RP.3.9), and a request that would change it is refused rather than quietly ignored.
    /// </summary>
    [RetryAdvice(ProblemRetry.Same)]
    public const string ProfileHandleFixed = "community.profile.handle_fixed.conflict";

    /// <summary>
    /// The picture is not one this account uploaded as a profile picture and PantryCooks has finished. The same
    /// words whether it is someone else's, was never there, or is still being rendered (PC-310's rule); waiting and
    /// asking again is the only thing a caller can usefully do, which is what <c>later</c> says.
    /// </summary>
    [RetryAdvice(ProblemRetry.Later)]
    public const string ProfilePictureNotReady = "community.profile.picture_not_ready.conflict";

    /// <summary>
    /// The account has sent as many readings of its profile today as PantryCooks takes from one account. The answer
    /// carries the caller's own figures and nobody else's.
    /// </summary>
    public const string ProfileTooMany = "community.profile.too_many.unprocessable";

    /// <summary>
    /// The visibility sent is not one a profile has (CM-13, RP.3.10): anything but <c>public</c> or <c>private</c>.
    /// </summary>
    public const string ProfileVisibilityInvalid = "community.profile.visibility.invalid";

    /// <summary>
    /// The report itself is not one that can be written (CM-13, RP.3.10): an unknown kind or category, a note that
    /// is missing where the category says nothing on its own, a note too long, an id where a handle belongs or a
    /// handle where an id does, or a page asked for in a way the route cannot answer.
    /// </summary>
    public const string ReportInvalid = "community.report.invalid";

    /// <summary>
    /// There is no such thing to report. The same answer for a review, a check-in or a cook that never existed and
    /// one whose account is gone; and every handle that <em>does</em> name a cook answers alike whatever a moderator
    /// decided about their page, so the button is never a way to ask what exists or what was turned down
    /// (<c>.claude/rules/api-contract.md</c>, "Shapes"; PC-361).
    /// </summary>
    public const string ReportSubjectNotFound = "community.report.subject.not_found";

    /// <summary>
    /// It is the caller's own. A member edits or deletes what they wrote; reporting it would ask a moderator to
    /// decide something its author can settle themselves.
    /// </summary>
    public const string ReportOwn = "community.report.own.unprocessable";

    /// <summary>
    /// The account has reported as many things today as PantryCooks takes from one account. The answer carries the
    /// caller's own figures and nobody else's.
    /// </summary>
    public const string ReportTooMany = "community.report.too_many.unprocessable";

    /// <summary>
    /// The block itself is not one that can be written (CM-13, RP.3.10): a handle that could never be one, or a page
    /// asked for in a way the route cannot answer.
    /// </summary>
    public const string BlockInvalid = "community.block.invalid";

    /// <summary>
    /// No profile holds that handle. Every handle that names a cook answers alike — public, private, waiting and
    /// refused — so a block never says what a moderator decided about somebody's page (PC-348's rule, PC-361).
    /// </summary>
    public const string BlockCookNotFound = "community.block.cook.not_found";

    /// <summary>It is the caller's own handle. Nobody blocks themselves.</summary>
    public const string BlockOwn = "community.block.own.unprocessable";

    /// <summary>
    /// The account has blocked as many cooks as PantryCooks holds for one account. The answer carries the caller's
    /// own figures and nobody else's; their own list is what they prune.
    /// </summary>
    public const string BlockTooMany = "community.block.too_many.unprocessable";
}

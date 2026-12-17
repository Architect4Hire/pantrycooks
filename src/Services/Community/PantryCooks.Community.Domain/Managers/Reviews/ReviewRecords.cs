namespace PantryCooks.Community.Domain.Managers.Reviews;

/// <summary>
/// One rating to write, after Business has checked it (CM-03, RP.3.7): whose, which recipe, how many stars and the
/// words, if any.
/// </summary>
/// <param name="RecipeId">The recipe, which Community's copy must hold as public.</param>
/// <param name="AccountId">The session's account. Never a request field (<c>.claude/rules/tenancy.md</c>).</param>
/// <param name="Stars">One to five.</param>
/// <param name="Body">The words as the author wrote them, trimmed, or null for a rating with none.</param>
internal sealed record RatingWrite(Guid RecipeId, Guid AccountId, int Stars, string? Body);

/// <summary>What a rating write did.</summary>
internal enum RatingWriteOutcome
{
    /// <summary>It was written: a new rating, a changed one, or words sent for moderation.</summary>
    Written,

    /// <summary>Community's copy holds no public recipe with that id. Nothing was written.</summary>
    UnknownRecipe,

    /// <summary>
    /// The account has sent as many reviews today as this deployment allows. The rating itself was not written
    /// either: a cook who is told "not today" has not rated it, and a half-written answer would be worse than a
    /// refusal.
    /// </summary>
    TooManyReviews,
}

/// <summary>What one rating write changed, which is what decides whether a recipe's figures are announced.</summary>
/// <param name="Outcome">What it did.</param>
/// <param name="FiguresMoved">
/// Whether the recipe's count, sum or published review count changed — the only reason to publish
/// <c>Community.RecipeRatingChanged.v1</c>. A cook rewording a review that is still with the moderators moves
/// nothing the public reads.
/// </param>
internal sealed record RatingWriteResult(RatingWriteOutcome Outcome, bool FiguresMoved);

/// <summary>
/// What a moderator's decision does to a review (CM-03, RP.3.7), worked out by Business and carried down, as an
/// <c>AdminAuditEntryDraft</c> is.
/// </summary>
/// <param name="ReviewId">The review the decision is about.</param>
/// <param name="BodyVersion">
/// The reading of the words it was made about. A review whose words have changed since is left alone (PC-263).
/// </param>
/// <param name="BodyState">The state the words are left in: one of <c>ReviewBodyStates</c>.</param>
/// <param name="Publish">Whether those words become the ones the public reads.</param>
/// <param name="Reason">The moderator's words, or null for an approval.</param>
/// <param name="Withdraw">
/// Whether this decision takes down a reading the public is already reading (CM-13, RP.3.10). True of anything but an
/// approval, and it only ever bites when the reading decided about <em>is</em> the published one — which a report is
/// what brings about (PC-358). An edit refused is a different reading from the published one, so what a moderator
/// passed stays on the page, exactly as RC-11 says (PC-325, PC-341). Changes asked of a reading that is public take
/// it down while its author fixes it (PC-362).
/// </param>
internal sealed record ReviewDecision(
    Guid ReviewId, int BodyVersion, string BodyState, bool Publish, string? Reason, bool Withdraw = false);

/// <summary>One recipe as Community's copy holds it, from Recipes' event or its internal read.</summary>
/// <param name="RecipeId">The recipe.</param>
/// <param name="Revision">Its place in the recipe's sequence; higher is newer.</param>
/// <param name="Title">The author's title.</param>
/// <param name="Slug">The slug its page is read by.</param>
/// <param name="PublishedAt">When it first became public.</param>
internal sealed record CommunityRecipeUpdate(
    Guid RecipeId,
    long Revision,
    string Title,
    string Slug,
    DateTimeOffset PublishedAt,
    Guid? AuthorAccountId = null)
{
    /// <summary>Why this recipe cannot be copied, or null when it can.</summary>
    public string? Problem() =>
        RecipeId == Guid.Empty ? "it names no recipe"
        : Revision <= 0 ? "its revision is not one"
        : string.IsNullOrWhiteSpace(Title) ? "it has no title"
        : string.IsNullOrWhiteSpace(Slug) ? "it has no slug"
        : null;
}

/// <summary>One recipe that has left the public, as <c>Recipes.RecipeHidden</c> describes it.</summary>
/// <param name="RecipeId">The recipe.</param>
/// <param name="Revision">Its place in the sequence, so a publication already in flight cannot put it back.</param>
internal sealed record CommunityRecipeRemoval(Guid RecipeId, long Revision)
{
    public string? Problem() =>
        RecipeId == Guid.Empty ? "it names no recipe" : Revision <= 0 ? "its revision is not one" : null;
}

/// <summary>What one pass of the nightly reconciliation found (CM-03, RP.3.7).</summary>
/// <param name="Read">How many recipes' rows it recomputed.</param>
/// <param name="Corrected">How many of them held figures that had drifted, each put right and announced again.</param>
public sealed record ReconcilePass(int Read, int Corrected);

/// <summary>
/// What a moderator's decision does to a review's words (CM-03, RP.3.7). A policy, pure, so the moderators' Business
/// and the review's own agree about it without either calling the other.
/// </summary>
internal static class ReviewModeration
{
    /// <summary>Whether a queued item is one of Community's own reviews.</summary>
    public static bool IsOwnReview(string kind, string subjectService) =>
        string.Equals(kind, PantryCooks.Community.Contracts.ModerationKinds.Review, StringComparison.Ordinal)
        && string.Equals(subjectService, Moderation.ModerationSubjectServices.Community, StringComparison.Ordinal);

    /// <summary>
    /// What <paramref name="decision"/> does to the queued item, or null when the item is not one of Community's own
    /// reviews — a submitted recipe is Recipes' to act on, by the event (<c>.claude/rules/community.md</c>).
    /// </summary>
    public static ReviewDecision? DecisionFor(
        string kind, string subjectService, Guid subjectId, int subjectVersion, string decision, string? reason)
    {
        if (!IsOwnReview(kind, subjectService))
        {
            return null;
        }

        var state = decision switch
        {
            PantryCooks.Community.Contracts.ModerationDecisions.Approved =>
                PantryCooks.Community.Contracts.ReviewBodyStates.Published,
            PantryCooks.Community.Contracts.ModerationDecisions.Rejected =>
                PantryCooks.Community.Contracts.ReviewBodyStates.Rejected,
            PantryCooks.Community.Contracts.ModerationDecisions.ChangesRequested =>
                PantryCooks.Community.Contracts.ReviewBodyStates.ChangesRequested,
            _ => throw new ArgumentOutOfRangeException(nameof(decision), decision, "That is not a decision."),
        };

        return new ReviewDecision(
            subjectId,
            subjectVersion,
            state,
            Publish: decision == PantryCooks.Community.Contracts.ModerationDecisions.Approved,
            reason,

            // Anything but an approval takes down the reading it was taken about, where that reading is the one the
            // public reads — which is what a report brings about, and the only way a published reading is ever judged
            // twice (CM-13, RP.3.10, PC-358). Changes asked of a reading that is *public* take it down while its
            // author fixes it: "nothing becomes public" cannot mean "and what is public stays there" (PC-362).
            Withdraw: decision != PantryCooks.Community.Contracts.ModerationDecisions.Approved);
    }
}

/// <summary>
/// One review as a moderator reads it (CM-03, RP.3.7): the whole of the words, not the opening the queue's row shows.
/// </summary>
/// <remarks>
/// Community owns the review, so reading it is a read of its own store and not a call to another service — which is
/// what PC-259 forbids, and the reason a moderator can read a review in full but only links to a recipe. Approving
/// words nobody could read would be a rubber stamp.
/// </remarks>
/// <param name="ReviewId">Community's id for the review.</param>
/// <param name="Stars">The rating it was written with.</param>
/// <param name="Body">The words as their author wrote them, in full. Untrusted text, wherever it is read.</param>
/// <param name="BodyState">Where those words are: one of <c>ReviewBodyStates</c>.</param>
/// <param name="RecipeId">The recipe rated, which the page links to.</param>
/// <param name="RecipeTitle">Its title, from Community's copy, or null where the copy has not caught up.</param>
/// <param name="RecipeSlug">Its slug, likewise.</param>
internal sealed record ReviewSubject(
    Guid ReviewId,
    int Stars,
    string Body,
    string BodyState,
    Guid RecipeId,
    string? RecipeTitle,
    string? RecipeSlug);

using PantryCooks.BuildingBlocks.Messages;

namespace PantryCooks.Community.Contracts;

/// <summary>
/// A recipe's rating has moved (CM-03, RP.3.7): a cook rated it, changed their rating, or a review's words were
/// published or taken down. The figures the public reads, every time they change.
/// </summary>
/// <remarks>
/// <para>
/// Search is the first consumer: a recipe's card draws the stars and the count, in the search results, the home feed
/// and the hubs alike, and Search holds no figure it was not sent. The recipe page does not read this — it reads
/// Community's own public read when it renders (<c>.claude/rules/seo-ssr.md</c>), so the page and the event can never
/// disagree about a recipe nobody has rated since.
/// </para>
/// <para>
/// <b>The average is worked out once, here.</b> Community keeps the count and the sum and divides them in one place,
/// rounded to two decimals, so a card, a page and a sort all read the same figure rather than three roundings of it
/// (<c>.claude/rules/recipes.md</c>: a figure a consumer re-derives is a second answer to one question).
/// </para>
/// <para>
/// <paramref name="Revision"/> rises with every message about the recipe, so a consumer applies one only when it is
/// newer than what it holds, in whatever order deliveries arrive (<c>.claude/rules/messaging.md</c>, "Consuming").
/// The nightly reconciliation publishes one too, and only where the figures it recomputed had drifted.
/// </para>
/// <para>
/// <b>Nothing about a person.</b> No author, no review text, no stars of anybody's in particular: a rating is one
/// account's and an average is nobody's.
/// </para>
/// </remarks>
/// <param name="RecipeId">The recipe rated.</param>
/// <param name="Revision">This message's place in the recipe's sequence; higher is newer.</param>
/// <param name="Average">
/// The mean of every rating, to two decimals, or null when the recipe has none — which is never 0, because nobody
/// rated it nought.
/// </param>
/// <param name="RatingCount">How many accounts have rated it.</param>
/// <param name="ReviewCount">How many of those ratings carry words a moderator has published.</param>
/// <param name="ChangedAt">When the figures last moved.</param>
[IntegrationEvent("Community.RecipeRatingChanged", 1)]
public sealed record RecipeRatingChangedV1(
    Guid RecipeId,
    long Revision,
    decimal? Average,
    int RatingCount,
    int ReviewCount,
    DateTimeOffset ChangedAt) : IIntegrationEvent;

/// <summary>
/// Where a review's words are (CM-03, RP.3.7). The stars are in the average from the moment they are written; only
/// the words wait for a person (<c>.claude/rules/community.md</c>, "Moderation").
/// </summary>
/// <remarks>
/// Published vocabulary, because the state is what an author's own read answers and what a page draws its "In review"
/// from. A rating with no words is <see cref="None"/> and is never queued: there is nothing in a number for a
/// moderator to judge.
/// </remarks>
public static class ReviewBodyStates
{
    /// <summary>A rating with no words. Nothing was submitted and nothing is waiting.</summary>
    public const string None = "none";

    /// <summary>The words are with the moderators.</summary>
    public const string Pending = "pending";

    /// <summary>A moderator passed them; they are what the public reads.</summary>
    public const string Published = "published";

    /// <summary>A moderator refused them, with a reason the author is shown.</summary>
    public const string Rejected = "rejected";

    /// <summary>A moderator asked for changes, with words about what to change.</summary>
    public const string ChangesRequested = "changes-requested";

    public static IReadOnlyList<string> All { get; } = [None, Pending, Published, Rejected, ChangesRequested];
}

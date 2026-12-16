using System.Globalization;
using PantryCooks.Community.Contracts;

namespace PantryCooks.Community.Domain.Managers.Reviews;

/// <summary>
/// What an account sends to rate a recipe (<c>PUT /api/v1/me/reviews/{recipeId}</c>, CM-03, RP.3.7).
/// </summary>
/// <remarks>
/// A replace, and there is no create: one rating per account per recipe means the replace <b>is</b> the operation, so
/// sending it twice leaves the same state and a lost answer costs nothing
/// (<c>.claude/rules/api-contract.md</c>, "Resource conventions").
/// </remarks>
/// <param name="Stars">One to five whole stars.</param>
/// <param name="Body">
/// The words, or null for a rating with none. Words go to a moderator before anyone else reads them; clearing them
/// takes the published ones down with the author's own hand, which needs no decision.
/// </param>
public sealed record WriteReviewViewModel(int? Stars, string? Body);

/// <summary>
/// A recipe's rating figures as every reader gets them (CM-03, RP.3.7): the average the server worked out, and the
/// two counts behind it.
/// </summary>
/// <remarks>
/// <see cref="Average"/> is null for a recipe nobody has rated, never 0: nobody rated it nought, and a page draws no
/// stars rather than five empty ones. The browser formats these figures and works out none of them
/// (<c>.claude/rules/frontend.md</c>).
/// </remarks>
/// <param name="Average">The mean of every rating, to two decimals, or null.</param>
/// <param name="RatingCount">How many accounts have rated it.</param>
/// <param name="ReviewCount">How many of those carry words a moderator has published.</param>
public sealed record RecipeRatingServiceModel(decimal? Average, int RatingCount, int ReviewCount);

/// <summary>
/// One published review as the public reads it (CM-03, RP.3.7).
/// </summary>
/// <remarks>
/// <b>A name only where its owner published one</b> (CM-08, RP.3.9, which closes PC-329). <see cref="Author"/> is the
/// author's public profile, and it is null wherever there is none — an account that never made a profile, one
/// waiting for a moderator, one a moderator refused, and one that has been deleted all answer alike, which is what
/// every review answered before profiles existed. The author key stays in the row for the erasure to find it by and
/// is still not a public fact: a byline is read from the profile its owner chose to publish.
/// </remarks>
/// <param name="Id">Community's id for the review, which is what a page keys its list on.</param>
/// <param name="Stars">The rating it was written with.</param>
/// <param name="Body">The words a moderator published.</param>
/// <param name="PublishedAt">When those words became public.</param>
/// <param name="Author">Who wrote it, where they have a public profile; null otherwise.</param>
public sealed record ReviewServiceModel(
    Guid Id,
    int Stars,
    string Body,
    DateTimeOffset PublishedAt,
    Profiles.ProfileBylineServiceModel? Author);

/// <summary>
/// One recipe's ratings and a page of its published reviews (<c>GET /api/v1/reviews?recipe=</c>, CM-03, RP.3.7).
/// </summary>
/// <param name="RecipeId">The recipe.</param>
/// <param name="Rating">Its figures.</param>
/// <param name="Reviews">This page of published reviews, most recently published first.</param>
/// <param name="NextCursor">What to ask for the next page, or null on the last.</param>
public sealed record RecipeReviewsServiceModel(
    Guid RecipeId,
    RecipeRatingServiceModel Rating,
    IReadOnlyList<ReviewServiceModel> Reviews,
    string? NextCursor);

/// <summary>
/// The signed-in account's own rating of one recipe (<c>GET</c>/<c>PUT /api/v1/me/reviews/{recipeId}</c>, CM-03,
/// RP.3.7): what it rated, what it wrote, where those words are and why.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Stars"/> is null when this account has not rated the recipe, which is the panel's "not rated yet" and
/// not an error: a read of your own rating is a question with an answer either way.
/// </para>
/// <para>
/// <see cref="Reason"/> is the moderator's own words. Community holds both the review and the decision, so this is
/// one read rather than two — PC-305 split a recipe's state from its reason because two services held them.
/// </para>
/// </remarks>
/// <param name="RecipeId">The recipe.</param>
/// <param name="Stars">One to five, or null when this account has not rated it.</param>
/// <param name="Body">The words as this account last wrote them, or null.</param>
/// <param name="BodyState">One of <c>ReviewBodyStates</c>: where those words are.</param>
/// <param name="Reason">Why, in the moderator's words, for a refusal or a request for changes; null otherwise.</param>
/// <param name="PublishedBody">The words the public reads now, or null — which may be an earlier reading of them.</param>
/// <param name="UpdatedAt">When this rating last changed, or null when there is none.</param>
/// <param name="Rating">The recipe's figures, so a panel shows the average beside your own stars without a second read.</param>
public sealed record MyReviewServiceModel(
    Guid RecipeId,
    int? Stars,
    string? Body,
    string BodyState,
    string? Reason,
    string? PublishedBody,
    DateTimeOffset? UpdatedAt,
    RecipeRatingServiceModel Rating);

/// <summary>What a review's own module decides about a deployment (CM-03, RP.3.7).</summary>
public sealed class CommunityReviewOptions
{
    public const string SectionName = "Community:Reviews";

    /// <summary>
    /// How many reviews with words one account may send for moderation in a rolling day.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Counted from the account's own queue rows rather than a counter in memory a restart forgets, as a
    /// submission's allowance is counted from its own rows (PC-307). Ratings with no words are not counted: a star
    /// is bounded already by one row per account per recipe, and by the gateway's <c>account</c> policy at the edge.
    /// </para>
    /// <para>
    /// <c>LimitedOperation</c> does not exist yet, as every prompt since RP.0.8 has recorded
    /// (<c>.claude/rules/backend.md</c>, "Limits"); this is the allowance that prompt will take over.
    /// </para>
    /// </remarks>
    public int MaxReviewsADay { get; set; } = 20;

    /// <summary>How many recipes one pass of the nightly reconciliation reads.</summary>
    public int ReconcileBatch { get; set; } = 200;

    /// <summary>Whether the nightly reconciliation runs at all. Off only where a deployment runs it another way.</summary>
    public bool ReconcileEnabled { get; set; } = true;
}

/// <summary>How many reviews one page holds.</summary>
internal static class ReviewPaging
{
    public const int DefaultPageSize = 20;

    public const int MaxPageSize = 50;
}

/// <summary>
/// Where a page of reviews ended, opaque to the caller: the instant and the id it ended on, in ticks, as the queue's
/// own cursor is written (<c>ModerationQueueCursor</c>).
/// </summary>
internal static class ReviewCursor
{
    public static string Write(DateTimeOffset publishedAt, Guid id) =>
        string.Create(CultureInfo.InvariantCulture, $"{publishedAt.UtcTicks}.{id:N}");

    public static (DateTimeOffset PublishedAt, Guid Id)? Read(string cursor)
    {
        var parts = cursor.Split('.');

        return parts.Length == 2
            && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            && ticks >= DateTimeOffset.MinValue.UtcTicks && ticks <= DateTimeOffset.MaxValue.UtcTicks
            && Guid.TryParseExact(parts[1], "N", out var id)
            ? (new DateTimeOffset(ticks, TimeSpan.Zero), id)
            : null;
    }
}

/// <summary>
/// A recipe's average, worked out in the one place it is worked out (CM-03, RP.3.7).
/// </summary>
/// <remarks>
/// The count and the sum are what the database holds, because a sum is what can be added to without reading it first.
/// Dividing them is arithmetic, which is deterministic domain code and never a model's and never a browser's
/// (<c>.claude/rules/ai.md</c>, <c>.claude/rules/frontend.md</c>). Rounded here, once, so the page, the card, the
/// event and the sort all read the same figure.
/// </remarks>
internal static class RatingAverage
{
    /// <summary>The mean of <paramref name="sum"/> over <paramref name="count"/>, or null for no ratings at all.</summary>
    public static decimal? Of(long sum, int count) => count <= 0
        ? null
        : Math.Round((decimal)sum / count, RatingBounds.AverageDecimals, MidpointRounding.AwayFromZero);

    /// <summary>One recipe's figures as every reader gets them.</summary>
    public static RecipeRatingServiceModel Figures(RecipeRatingSummary? summary) => summary is null
        ? new RecipeRatingServiceModel(null, 0, 0)
        : new RecipeRatingServiceModel(
            Of(summary.RatingSum, summary.RatingCount), summary.RatingCount, summary.ReviewCount);
}

/// <summary>How a review's rows become what a reader reads.</summary>
internal static class ReviewMapping
{
    /// <summary>One published review for the public page. Only ever called for a row that has published words.</summary>
    public static ReviewServiceModel ToPublicModel(
        RecipeReview review, IReadOnlyDictionary<Guid, Profiles.CommunityProfile> bylines) => new(
        review.Id,
        review.Stars,
        review.PublishedBody ?? string.Empty,
        review.PublishedAt ?? review.UpdatedAt,

        // Whose it is, where its author published a profile; null for an author who has not (PC-329's rule, kept by
        // the prompt that closed it).
        Profiles.ProfileMapping.Byline(ByAuthor(review.AuthorAccountId, bylines)));

    /// <summary>The author's profile, where there is one in hand.</summary>
    private static Profiles.CommunityProfile? ByAuthor(
        Guid? authorAccountId, IReadOnlyDictionary<Guid, Profiles.CommunityProfile> bylines) =>
        authorAccountId is { } author && bylines.TryGetValue(author, out var profile) ? profile : null;

    /// <summary>The account's own rating, or the empty answer when it has none.</summary>
    public static MyReviewServiceModel ToMyModel(
        Guid recipeId, RecipeReview? review, RecipeRatingSummary? summary) => new(
        recipeId,
        review?.Stars,
        review?.Body,
        review?.BodyState ?? ReviewBodyStates.None,
        review?.BodyReason,
        review?.PublishedBody,
        review?.UpdatedAt,
        RatingAverage.Figures(summary));
}

/// <summary>
/// The event a recipe's figures travel on (CM-03, RP.3.7), made in one place.
/// </summary>
/// <remarks>
/// Two writers announce a recipe: a rating, and the nightly reconciliation that found the figure had drifted. Both
/// build the message here, from the row the database holds rather than from figures a caller had in hand, so a
/// consumer can never be told something the store does not say.
/// </remarks>
internal static class RatingAnnouncements
{
    public static RecipeRatingChangedV1 For(RecipeRatingSummary summary, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(summary);

        return new RecipeRatingChangedV1(
            summary.RecipeId,
            summary.Revision,
            RatingAverage.Of(summary.RatingSum, summary.RatingCount),
            summary.RatingCount,
            summary.ReviewCount,
            now);
    }
}

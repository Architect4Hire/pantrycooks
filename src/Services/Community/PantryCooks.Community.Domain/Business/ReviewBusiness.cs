using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Community.Domain.Data;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Domain.Managers.Reviews;

namespace PantryCooks.Community.Domain.Business;

/// <summary>
/// What a rating and a review may be (CM-03, RP.3.7): the stars a cook may give, the words they may write, how a
/// page of them is asked for, and what an edit does. The arithmetic of an average is
/// <see cref="RatingAverage"/>'s and the deltas are the data layer's; the rules are here.
/// </summary>
internal interface IReviewBusiness
{
    /// <summary>A recipe's figures and one page of its published reviews, for any visitor.</summary>
    /// <param name="recipeId">The recipe.</param>
    /// <param name="cursor">Where the last page ended.</param>
    /// <param name="limit">How many rows.</param>
    /// <param name="viewerAccountId">
    /// The signed-in reader, or null for an anonymous one (CM-13, RP.3.10). A reader who has blocked a cook, or whom
    /// a cook has blocked, is not shown their words; the recipe's figures are the same for everybody.
    /// </param>
    /// <param name="cancellationToken">The token.</param>
    Task<OperationResult<RecipeReviewsServiceModel>> ReadAsync(
        Guid recipeId, string? cursor, int? limit, Guid? viewerAccountId, CancellationToken cancellationToken);

    /// <summary>One account's own rating of one recipe, with the recipe's figures beside it.</summary>
    Task<OperationResult<MyReviewServiceModel>> ReadForAccountAsync(
        Guid accountId, Guid recipeId, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces one account's rating of one recipe. New words go to a moderator; the words already published stay
    /// public until the new ones are passed.
    /// </summary>
    Task<OperationResult<MyReviewServiceModel>> WriteAsync(
        Guid accountId, Guid recipeId, WriteReviewViewModel input, CancellationToken cancellationToken);

}

internal sealed class ReviewBusiness(
    IReviewDataLayer reviews, IOptions<CommunityReviewOptions> options) : IReviewBusiness
{
    public async Task<OperationResult<RecipeReviewsServiceModel>> ReadAsync(
        Guid recipeId, string? cursor, int? limit, Guid? viewerAccountId, CancellationToken cancellationToken)
    {
        if (recipeId == Guid.Empty)
        {
            return OperationError.ForField(
                CommunityErrorCodes.ReviewInvalid, "Say which recipe.", "recipe", "Send the recipe's id.");
        }

        if (limit is { } size && (size < 1 || size > ReviewPaging.MaxPageSize))
        {
            return OperationError.ForField(
                CommunityErrorCodes.ReviewInvalid,
                "That is not a page size.",
                "limit",
                $"Ask for between 1 and {ReviewPaging.MaxPageSize}.");
        }

        (DateTimeOffset PublishedAt, Guid Id)? after = null;
        if (!string.IsNullOrWhiteSpace(cursor))
        {
            after = ReviewCursor.Read(cursor);
            if (after is null)
            {
                return OperationError.ForField(
                    CommunityErrorCodes.CursorInvalid,
                    "That is not a cursor this page wrote.",
                    "cursor",
                    "Leave it out to read from the start.");
            }
        }

        var take = limit ?? ReviewPaging.DefaultPageSize;

        // A recipe Community has not heard of answers no ratings rather than a 404: the page asking is rendering a
        // recipe Recipes has already published, and "nobody has rated this" is the true answer whether the copy has
        // caught up or not. Nothing about who else exists is disclosed either way.
        var (summary, found, bylines) = await reviews
            .ReadPublishedAsync(recipeId, after, take + 1, viewerAccountId, cancellationToken)
            .ConfigureAwait(false);

        var page = found.Take(take).ToList();

        return new RecipeReviewsServiceModel(
            recipeId,
            RatingAverage.Figures(summary),
            [.. page.Select(review => ReviewMapping.ToPublicModel(review, bylines))],
            found.Count > take
                ? ReviewCursor.Write(page[^1].PublishedAt ?? page[^1].UpdatedAt, page[^1].Id)
                : null);
    }

    public async Task<OperationResult<MyReviewServiceModel>> ReadForAccountAsync(
        Guid accountId, Guid recipeId, CancellationToken cancellationToken)
    {
        if (recipeId == Guid.Empty)
        {
            return OperationError.ForField(
                CommunityErrorCodes.ReviewInvalid, "Say which recipe.", "recipeId", "Send the recipe's id.");
        }

        var (review, summary) = await reviews
            .ReadForAccountAsync(recipeId, accountId, cancellationToken)
            .ConfigureAwait(false);

        return ReviewMapping.ToMyModel(recipeId, review, summary);
    }

    public async Task<OperationResult<MyReviewServiceModel>> WriteAsync(
        Guid accountId, Guid recipeId, WriteReviewViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (recipeId == Guid.Empty)
        {
            return OperationError.ForField(
                CommunityErrorCodes.ReviewInvalid, "Say which recipe.", "recipeId", "Send the recipe's id.");
        }

        if (input.Stars is not { } stars)
        {
            return OperationError.ForField(
                CommunityErrorCodes.ReviewInvalid,
                "Say how many stars.",
                "stars",
                $"Send a whole number from {RatingBounds.Lowest} to {RatingBounds.Highest}.");
        }

        if (stars < RatingBounds.Lowest || stars > RatingBounds.Highest)
        {
            return OperationError.ForField(
                CommunityErrorCodes.ReviewInvalid,
                "That is not a rating.",
                "stars",
                $"Send a whole number from {RatingBounds.Lowest} to {RatingBounds.Highest}.");
        }

        var words = string.IsNullOrWhiteSpace(input.Body) ? null : input.Body.Trim();

        if (words is { Length: > ReviewLengths.Body })
        {
            return OperationError.ForField(
                CommunityErrorCodes.ReviewInvalid,
                "That review is too long.",
                "body",
                $"Use at most {ReviewLengths.Body} characters.");
        }

        if (words is not null && words.Length < ReviewLengths.MinimumBody)
        {
            return OperationError.ForField(
                CommunityErrorCodes.ReviewInvalid,
                "That is too short to be a review.",
                "body",
                "Say a little about how it went, or leave it out and give the stars alone.");
        }

        var written = await reviews
            .WriteRatingAsync(new RatingWrite(recipeId, accountId, stars, words), cancellationToken)
            .ConfigureAwait(false);

        return written.Outcome switch
        {
            RatingWriteOutcome.Written =>
                await ReadForAccountAsync(accountId, recipeId, cancellationToken).ConfigureAwait(false),

            // The same answer for a recipe that does not exist, one that was never published, a draft, somebody's
            // private copy and one that has been taken down. A rating never tells a stranger which (PC-217's rule).
            RatingWriteOutcome.UnknownRecipe => OperationError.Of(
                CommunityErrorCodes.ReviewRecipeNotFound, "There is no such recipe."),

            _ => OperationError.ForField(
                CommunityErrorCodes.ReviewTooMany,
                $"You have written {options.Value.MaxReviewsADay} reviews today, which is as many as PantryCooks "
                + "takes from one account in a day.",
                "body",
                "Give the stars now and write the words tomorrow."),
        };
    }
}

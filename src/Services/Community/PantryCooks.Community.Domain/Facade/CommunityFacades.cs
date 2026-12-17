using Microsoft.Extensions.Logging;
using PantryCooks.Ai.Contracts;
using PantryCooks.BuildingBlocks.Analytics;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Business;
using PantryCooks.Community.Domain.Data;
using PantryCooks.Community.Domain.Managers.MadeIts;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Domain.Managers.Profiles;
using PantryCooks.Community.Domain.Managers.Reports;
using PantryCooks.Community.Domain.Managers.Reviews;
using PantryCooks.Media.Contracts;
using PantryCooks.Recipes.Contracts;

namespace PantryCooks.Community.Domain.Facade;

/// <summary>
/// The moderators' boundary (<c>/api/v1/admin/moderation</c>, AD-02). The route policy admits the <c>Moderator</c>
/// platform role only; nothing here takes an account from the request — who decided is read from the session, as the
/// audit log reads it (RP.3.1).
/// </summary>
public interface IModerationFacade
{
    /// <summary>
    /// One page of the queue, oldest first. <c>state</c> is <c>pending</c> (the default), one decided state, or
    /// <c>all</c>; <c>kind</c> narrows it to one kind of thing.
    /// </summary>
    /// <param name="state">The state to answer; <c>pending</c> by default.</param>
    /// <param name="kind">One kind of thing, or every kind.</param>
    /// <param name="sort">
    /// <c>queued</c> (the default, oldest first) or <c>risk</c>, which puts what a model scored highest first.
    /// </param>
    /// <param name="cursor">Where the last page ended, written in the same order.</param>
    /// <param name="limit">How many rows.</param>
    /// <param name="cancellationToken">The token.</param>
    Task<OperationResult<ModerationQueueServiceModel>> ListAsync(
        string? state, string? kind, string? sort, string? cursor, int? limit, CancellationToken cancellationToken);

    /// <summary>One item with every decision ever taken on it.</summary>
    Task<OperationResult<ModerationItemDetailServiceModel>> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Records a moderator's decision, from the version the item was read at, and tells the service that owns the
    /// thing. A refusal and a request for changes say why.
    /// </summary>
    Task<OperationResult<ModerationItemDetailServiceModel>> DecideAsync(
        Guid id, DecideModerationItemViewModel input, CancellationToken cancellationToken);
}

/// <summary>
/// What moderation has decided about an account's own submissions (<c>/api/v1/me/moderation/decisions</c>, CM-01,
/// RP.3.5): the words a moderator wrote, read by the person they were written for.
/// </summary>
/// <remarks>
/// <para>
/// The account is the session's, read from the gateway's user token and never from a body, a query string or a
/// header (<c>.claude/rules/tenancy.md</c>, "Resolution"); a service token is refused. The <c>subject</c> a request
/// names narrows the rows this account submitted and can never widen them.
/// </para>
/// <para>
/// This is the other half of RP.3.5's answer to "why was my recipe not published" (PC-305). The recipe's own state
/// is Recipes' (<c>/api/v1/me/submissions</c>); the <b>reason</b> is Community's, because the decision event
/// deliberately carries none (PC-257) and the words stay where a moderator wrote them. Community makes no call to
/// read the recipe, and Recipes makes none to read the words: the author's page reads both and shows one thing.
/// </para>
/// </remarks>
public interface IAuthorModerationFacade
{
    /// <summary>
    /// One page of what has been decided about this account's own submissions, newest in the queue first.
    /// </summary>
    /// <param name="service">One service's subjects only, or null for every service's.</param>
    /// <param name="subject">One subject only — a recipe id — or null for all of them.</param>
    /// <param name="cursor">Where the last page ended.</param>
    /// <param name="limit">How many rows.</param>
    /// <param name="cancellationToken">The token.</param>
    Task<OperationResult<AuthorModerationPageServiceModel>> ListAsync(
        string? service, Guid? subject, string? cursor, int? limit, CancellationToken cancellationToken);
}

/// <summary>
/// Where things enter the queue (RP.3.2): the event consumers' boundary, never a route. Another service submits an
/// item by publishing its own event; Community never offers a way to put something in someone else's name
/// (<c>.claude/rules/community.md</c>, "Moderation").
/// </summary>
public interface IModerationIntakeFacade
{
    /// <summary>
    /// Queues one submitted recipe. True when the queue holds it as a result — newly, or waiting again after changes
    /// were asked for; false when it was already there or already judged. Null when the message cannot be queued at
    /// all, which the consumer dead-letters.
    /// </summary>
    Task<bool?> QueueRecipeSubmissionAsync(RecipeSubmittedV1 message, CancellationToken cancellationToken);
}

/// <summary>
/// Where a model's reading of a queued item arrives (AI-07, RP.3.4): the AI service's answer, by event, never a
/// route. The AI service does the work because Community asked it to on <c>ai-requests</c>, and only an answer
/// naming a task Community is still waiting on is written.
/// </summary>
/// <remarks>
/// <b>Nothing here decides anything.</b> Writing a score changes no item's state, and a moderator's decision reads
/// none of it (<c>.claude/rules/community.md</c>, "Moderation").
/// </remarks>
public interface IModerationScoringFacade
{
    /// <summary>
    /// Records what a model found. True when the item now carries it; false when nothing was written — the item is
    /// gone, has been asked about again since, or the answer was not one the platform publishes — which a consumer
    /// completes rather than retries.
    /// </summary>
    Task<bool> ScoreAsync(ModerationScoredV1 message, CancellationToken cancellationToken);

    /// <summary>
    /// Records that the AI service could not do the work, so the moderator is told rather than shown an absence that
    /// reads like a clean score.
    /// </summary>
    Task<bool> ScoreUnavailableAsync(AiTaskFailedV1 message, CancellationToken cancellationToken);
}

/// <summary>
/// What a service the AI service's run reads back about one queued item (AI-07, RP.3.4): the <c>/internal/v1</c>
/// boundary. Service tokens only, and only what Community itself holds.
/// </summary>
public interface IModerationQueueReadFacade
{
    /// <summary>One queued item, or null when Community holds none with that id.</summary>
    Task<ModerationQueueItemV1?> FindForServiceAsync(Guid itemId, CancellationToken cancellationToken);
}

/// <summary>Community's part of an account's deletion (PC-53).</summary>
public interface ICommunityErasureFacade
{
    /// <summary>
    /// Clears the account from the queue — what it submitted and what it decided — and publishes Community's answer
    /// in the rows' own transaction. Answers how many rows lost the account.
    /// </summary>
    Task<int> EraseAccountAsync(string accountId, CancellationToken cancellationToken);
}

internal sealed class ModerationFacade(IModerationBusiness business) : IModerationFacade
{
    public Task<OperationResult<ModerationQueueServiceModel>> ListAsync(
        string? state, string? kind, string? sort, string? cursor, int? limit, CancellationToken cancellationToken) =>
        business.ListAsync(state, kind, sort, cursor, limit, cancellationToken);

    public Task<OperationResult<ModerationItemDetailServiceModel>> GetAsync(Guid id, CancellationToken cancellationToken) =>
        business.GetAsync(id, cancellationToken);

    public Task<OperationResult<ModerationItemDetailServiceModel>> DecideAsync(
        Guid id, DecideModerationItemViewModel input, CancellationToken cancellationToken) =>
        business.DecideAsync(id, input, cancellationToken);
}

internal sealed class AuthorModerationFacade(IModerationBusiness business, ICurrentCaller caller)
    : IAuthorModerationFacade
{
    public async Task<OperationResult<AuthorModerationPageServiceModel>> ListAsync(
        string? service, Guid? subject, string? cursor, int? limit, CancellationToken cancellationToken) =>
        caller.IsUser && Guid.TryParse(caller.AccountId, out var accountId)
            ? await business.ListForAuthorAsync(accountId, service, subject, cursor, limit, cancellationToken)
                .ConfigureAwait(false)

            // No session, or a service token — which the route's own policy has already refused, so this is the
            // belt the facade wears anyway. An empty page, because "nothing was decided about anything of yours" is
            // the true answer and says nothing about anyone else's; Recipes answers its own routes with a 404
            // instead, and the two differ because what they are asked for differs — a submission either is this
            // account's or is not, and a page of decisions is a list that may simply be empty.
            : new AuthorModerationPageServiceModel([], null);
}

internal sealed partial class ModerationIntakeFacade(
    IModerationBusiness business, ILogger<ModerationIntakeFacade> logger) : IModerationIntakeFacade
{
    public async Task<bool?> QueueRecipeSubmissionAsync(RecipeSubmittedV1 message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        var intake = new ModerationIntake(
            ModerationKinds.RecipeSubmission,
            RecipesService.Name,
            message.RecipeId,
            message.Version,
            Guid.TryParse(message.AuthorAccountId, out var author) ? author : null,
            message.Title ?? string.Empty,
            message.SubmittedAt);

        var outcome = await business.QueueAsync(intake, cancellationToken).ConfigureAwait(false);
        if (outcome is null)
        {
            return null;
        }

        // The kind and the outcome, never the title: what a cook called their recipe is not a log line.
        LogIntake(logger, outcome.Value, ModerationKinds.RecipeSubmission);

        return outcome is IntakeOutcome.Queued or IntakeOutcome.Requeued;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "A submitted item was {Outcome} in the moderation queue ({Kind}).")]
    private static partial void LogIntake(ILogger logger, IntakeOutcome outcome, string kind);
}

internal sealed partial class ModerationScoringFacade(
    IModerationBusiness business, ILogger<ModerationScoringFacade> logger) : IModerationScoringFacade
{
    public async Task<bool> ScoreAsync(ModerationScoredV1 message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        var written = await business.ScoreAsync(
            new ModerationScoredIntake(
                message.TaskId,
                message.ItemId,
                message.Spam,
                message.Toxicity,
                message.Flags ?? [],
                message.Note,
                message.ModelName ?? string.Empty,
                message.PromptTemplateId ?? string.Empty,
                message.PromptTemplateVersion ?? string.Empty,
                message.ScoredAt),
            cancellationToken).ConfigureAwait(false);

        // The figures and whether they landed, never the note: a sentence a model wrote about a cook's title is not
        // a log line (.claude/rules/ai.md, "Output lifecycle and labeling").
        LogScored(logger, message.ItemId, message.Spam, message.Toxicity, written);

        return written;
    }

    public async Task<bool> ScoreUnavailableAsync(AiTaskFailedV1 message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        // Only this capability's failures. The AI service's subscription is filtered to the event, not to the kind,
        // so another capability's failure may be delivered here once one exists — and a task id this service never
        // chose would find no row anyway.
        if (!string.Equals(message.Kind, AiTaskKinds.ModerationScore, StringComparison.Ordinal))
        {
            return false;
        }

        var written = await business
            .ScoreUnavailableAsync(message.TaskId, message.Reason ?? string.Empty, cancellationToken)
            .ConfigureAwait(false);

        LogScoreUnavailable(logger, message.TaskId, message.Reason, written);

        return written;
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "A moderation item was scored. itemId={ItemId} spam={Spam} toxicity={Toxicity} stored={Stored}")]
    private static partial void LogScored(ILogger logger, Guid itemId, int spam, int toxicity, bool stored);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "A moderation score could not be made. taskId={TaskId} reason={Reason} stored={Stored}")]
    private static partial void LogScoreUnavailable(ILogger logger, Guid taskId, string? reason, bool stored);
}

internal sealed class ModerationQueueReadFacade(IModerationBusiness business) : IModerationQueueReadFacade
{
    public Task<ModerationQueueItemV1?> FindForServiceAsync(Guid itemId, CancellationToken cancellationToken) =>
        business.FindForServiceAsync(itemId, cancellationToken);
}

internal sealed class CommunityErasureFacade(IModerationBusiness moderation) : ICommunityErasureFacade
{
    public Task<int> EraseAccountAsync(string accountId, CancellationToken cancellationToken) =>
        Guid.TryParse(accountId, out var account)
            ? moderation.EraseAccountAsync(account, cancellationToken)

            // An account id the producer's outbox wrote is still checked to be one (.claude/rules/messaging.md).
            : throw new ArgumentException("Not an account id.", nameof(accountId));
}

/// <summary>
/// A recipe's ratings and published reviews, for any visitor (<c>/api/v1/reviews</c>, CM-03, RP.3.7). Anonymous: the
/// figures and the words on a public recipe page are public content.
/// </summary>
/// <remarks>
/// The recipe page reads this when it renders, beside Recipes' own read, and a slow Community renders a placeholder
/// rather than failing the page (<c>.claude/rules/seo-ssr.md</c>). Nothing personal is in the answer: a review
/// carries no name and no account id, because Community holds no profile until RP.3.9.
/// </remarks>
public interface IRecipeReviewFacade
{
    /// <summary>A recipe's figures and one page of its published reviews, most recently published first.</summary>
    Task<OperationResult<RecipeReviewsServiceModel>> ReadAsync(
        Guid recipeId, string? cursor, int? limit, CancellationToken cancellationToken);
}

/// <summary>
/// The signed-in account's own rating of a recipe (<c>/api/v1/me/reviews</c>, CM-03, RP.3.7): read it, and replace
/// it.
/// </summary>
/// <remarks>
/// <para>
/// The account is the session's, read from the gateway's user token and never from a body, a query string or a
/// header (<c>.claude/rules/tenancy.md</c>, "Resolution"); a service token is refused, because no service rates a
/// recipe for a person.
/// </para>
/// <para>
/// <b>Nothing here publishes words.</b> A rating's stars are in the average at once — a number has nothing in it for
/// a moderator to judge — and its words reach the public only when a person has passed them
/// (<c>.claude/rules/community.md</c>). There is no operation on this route that writes
/// <c>published</c>, which is what makes the restriction a property of the API rather than a rule to remember.
/// </para>
/// </remarks>
public interface IMyReviewFacade
{
    /// <summary>This account's rating of one recipe, or the empty answer when it has not rated it.</summary>
    Task<OperationResult<MyReviewServiceModel>> ReadAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>Replaces this account's rating of one recipe, words and all.</summary>
    Task<OperationResult<MyReviewServiceModel>> WriteAsync(
        Guid recipeId, WriteReviewViewModel input, CancellationToken cancellationToken);
}

/// <summary>
/// Community's copy of the published recipes (CM-03, RP.3.7): the event consumers' boundary, and the fill that
/// catches a copy up when the service starts (PC-179's rule, applied here).
/// </summary>
/// <remarks>
/// It is what makes "you may rate a recipe that is public" a question Community answers without calling Recipes on
/// every write. Without it, words about any id at all would reach the moderators' queue.
/// </remarks>
public interface IReviewProjectionFacade
{
    /// <summary>Copies one published recipe. Null when the message cannot be copied at all, which the consumer dead-letters.</summary>
    Task<(bool Applied, string? Problem)> ApplyRecipeAsync(
        RecipeVersionPublishedV1 message, CancellationToken cancellationToken);

    /// <summary>Marks one recipe hidden, so it takes no new ratings.</summary>
    Task<(bool Applied, string? Problem)> ApplyRecipeRemovalAsync(
        RecipeHiddenV1 message, CancellationToken cancellationToken);

    /// <summary>Fills the copy from Recipes until the fill has once completed; answers how many were written.</summary>
    Task<int> BackfillRecipesAsync(CancellationToken cancellationToken);
}

/// <summary>
/// The nightly reconciliation of every recipe's figures (CM-03, RP.3.7): what the restriction's "reconciled nightly"
/// is.
/// </summary>
/// <remarks>
/// Incremental arithmetic is exact inside a transaction and is no proof against a row repaired by hand, a bug or a
/// restore. A pass recomputes each recipe's count and sum from its own rows, corrects what had drifted, and
/// announces the recipe again — because every card has been drawing the figure that was wrong.
/// </remarks>
public interface IReviewReconcileFacade
{
    /// <summary>One pass: the recipes read least recently, each recomputed from its rows.</summary>
    Task<ReconcilePass> ReconcileAsync(CancellationToken cancellationToken);
}

internal sealed class RecipeReviewFacade(IReviewBusiness reviews, ICurrentCaller caller) : IRecipeReviewFacade
{
    public Task<OperationResult<RecipeReviewsServiceModel>> ReadAsync(
        Guid recipeId, string? cursor, int? limit, CancellationToken cancellationToken) =>
        reviews.ReadAsync(recipeId, cursor, limit, CommunityReaders.Of(caller), cancellationToken);
}

internal sealed class MyReviewFacade(
    IReviewBusiness reviews, ICurrentCaller caller, IAnalyticsLog analytics) : IMyReviewFacade
{
    public async Task<OperationResult<MyReviewServiceModel>> ReadAsync(
        Guid recipeId, CancellationToken cancellationToken) =>
        Account() is { } accountId
            ? await reviews.ReadForAccountAsync(accountId, recipeId, cancellationToken).ConfigureAwait(false)
            : NoAccount();

    public async Task<OperationResult<MyReviewServiceModel>> WriteAsync(
        Guid recipeId, WriteReviewViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (Account() is not { } accountId)
        {
            return NoAccount();
        }

        var result = await reviews.WriteAsync(accountId, recipeId, input, cancellationToken).ConfigureAwait(false);

        // One rating written, and only when it was: a refused request did nothing worth measuring
        // (.claude/rules/analytics.md). The stars as a count and whether there were words — never the words, which
        // no field of any kind could hold. Anonymous, because Community has not declared that it erases its funnel
        // rows (ErasesAnalyticsAccounts, PC-82), so the row names nobody whatever the caller consented to.
        if (result.Succeeded)
        {
            analytics.Record(AnalyticsEventNames.ReviewSubmitted, fields => fields
                .Id("recipeId", recipeId)
                .Count("rating", input.Stars ?? 0)
                .Flag("hasText", !string.IsNullOrWhiteSpace(input.Body)));
        }

        return result;
    }

    /// <summary>The session's account, or null for an anonymous caller or a service token.</summary>
    private Guid? Account() =>
        caller.IsUser && Guid.TryParse(caller.AccountId, out var accountId) ? accountId : null;

    /// <summary>
    /// No session, or a service token — which the route's own policy has already refused, so this is the belt the
    /// facade wears anyway. A 404, because a rating of nobody's is a record that does not exist.
    /// </summary>
    private static OperationError NoAccount() => OperationError.Of(
        CommunityErrorCodes.ReviewRecipeNotFound, "There is no such recipe.");
}

internal sealed partial class ReviewProjectionFacade(
    IReviewProjectionBusiness projection, ILogger<ReviewProjectionFacade> logger) : IReviewProjectionFacade
{
    public Task<(bool Applied, string? Problem)> ApplyRecipeAsync(
        RecipeVersionPublishedV1 message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        return projection.ApplyRecipeAsync(
            new CommunityRecipeUpdate(
                message.RecipeId, message.Revision, message.Title ?? string.Empty, message.Slug ?? string.Empty,
                message.PublishedAt,

                // Who wrote it, for the profile that lists it (CM-08, RP.3.9). Null from a producer that predates
                // the field, which the copy holds as "nobody is named" rather than as an author of its own.
                message.AuthorAccountId),
            cancellationToken);
    }

    public Task<(bool Applied, string? Problem)> ApplyRecipeRemovalAsync(
        RecipeHiddenV1 message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        return projection.ApplyRecipeRemovalAsync(
            new CommunityRecipeRemoval(message.RecipeId, message.Revision), cancellationToken);
    }

    public async Task<int> BackfillRecipesAsync(CancellationToken cancellationToken)
    {
        var written = await projection.BackfillRecipesAsync(cancellationToken).ConfigureAwait(false);
        LogFilled(logger, written);
        return written;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Community's copy of the published recipes is filled; {Written} were written.")]
    private static partial void LogFilled(ILogger logger, int written);
}

internal sealed class ReviewReconcileFacade(IReviewProjectionBusiness projection) : IReviewReconcileFacade
{
    public Task<ReconcilePass> ReconcileAsync(CancellationToken cancellationToken) =>
        projection.ReconcileAsync(cancellationToken);
}

/// <summary>
/// A recipe's made-it figures and its gallery, for any visitor (<c>/api/v1/made-its</c>, CM-04, RP.3.8). Anonymous:
/// the count and the photographs on a public recipe page are public content.
/// </summary>
/// <remarks>
/// The recipe page reads this when it renders, beside Recipes' own read and the reviews', and a slow Community
/// renders a placeholder rather than failing the page (<c>.claude/rules/seo-ssr.md</c>). Nothing personal is in the
/// answer: a check-in carries no name and no account id, because Community holds no profile until RP.3.9.
/// </remarks>
public interface IRecipeMadeItFacade
{
    /// <summary>A recipe's figures and one page of its gallery, most recently published first.</summary>
    Task<OperationResult<RecipeMadeItsServiceModel>> ReadAsync(
        Guid recipeId, string? cursor, int? limit, CancellationToken cancellationToken);
}

/// <summary>
/// The signed-in account's own check-in of a recipe (<c>/api/v1/me/made-its</c>, CM-04, RP.3.8): read today's, and
/// replace it.
/// </summary>
/// <remarks>
/// <para>
/// The account is the session's, read from the gateway's user token and never from a body, a query string or a
/// header (<c>.claude/rules/tenancy.md</c>, "Resolution"); a service token is refused, because no service cooks a
/// recipe for a person.
/// </para>
/// <para>
/// <b>Nothing here publishes a note or a photograph.</b> The check-in counts at once — there is nothing in "I made
/// this" for a moderator to judge — and what it shows reaches the gallery only when a person has passed it
/// (<c>.claude/rules/community.md</c>). There is no operation on this route that writes <c>published</c>, which is
/// what makes the restriction a property of the API rather than a rule to remember.
/// </para>
/// </remarks>
public interface IMyMadeItFacade
{
    /// <summary>This account's check-in of one recipe for today, or the empty answer when it has none.</summary>
    Task<OperationResult<MyMadeItServiceModel>> ReadAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>Replaces this account's check-in of one recipe for today, note, photographs and all.</summary>
    Task<OperationResult<MyMadeItServiceModel>> WriteAsync(
        Guid recipeId, WriteMadeItViewModel input, CancellationToken cancellationToken);
}

/// <summary>
/// Where Media's ready pictures enter Community (CM-04, RP.3.8): the event consumer's boundary, never a route. The
/// photo pipeline is the only way a picture reaches a check-in.
/// </summary>
public interface ICommunityPictureFacade
{
    /// <summary>Applies one <c>Media.MediaReady.v1</c>; false when nothing was kept.</summary>
    Task<bool> ApplyReadyPictureAsync(
        MediaReadyV1 picture, DateTimeOffset occurredAt, CancellationToken cancellationToken);
}

internal sealed class RecipeMadeItFacade(IMadeItBusiness madeIts, ICurrentCaller caller) : IRecipeMadeItFacade
{
    public Task<OperationResult<RecipeMadeItsServiceModel>> ReadAsync(
        Guid recipeId, string? cursor, int? limit, CancellationToken cancellationToken) =>
        madeIts.ReadAsync(recipeId, cursor, limit, CommunityReaders.Of(caller), cancellationToken);
}

internal sealed class MyMadeItFacade(
    IMadeItBusiness madeIts, ICurrentCaller caller, IAnalyticsLog analytics) : IMyMadeItFacade
{
    public async Task<OperationResult<MyMadeItServiceModel>> ReadAsync(
        Guid recipeId, CancellationToken cancellationToken) =>
        Account() is { } accountId
            ? await madeIts.ReadForAccountAsync(accountId, recipeId, cancellationToken).ConfigureAwait(false)
            : NoAccount();

    public async Task<OperationResult<MyMadeItServiceModel>> WriteAsync(
        Guid recipeId, WriteMadeItViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (Account() is not { } accountId)
        {
            return NoAccount();
        }

        var result = await madeIts.WriteAsync(accountId, recipeId, input, cancellationToken).ConfigureAwait(false);

        // One check-in written, and only when it was: a refused request did nothing worth measuring
        // (.claude/rules/analytics.md). Which recipe, how many photographs as a count, and whether there were words —
        // never the words, which no field of any kind could hold. Anonymous, because Community has not declared that
        // it erases its funnel rows (ErasesAnalyticsAccounts, PC-82).
        if (result.Succeeded)
        {
            analytics.Record(AnalyticsEventNames.MadeItRecorded, fields => fields
                .Id("recipeId", recipeId)
                .Count("photoCount", input.PhotoAssetIds?.Count ?? 0)
                .Flag("hasText", !string.IsNullOrWhiteSpace(input.Note)));
        }

        return result;
    }

    /// <summary>The session's account, or null for an anonymous caller or a service token.</summary>
    private Guid? Account() =>
        caller.IsUser && Guid.TryParse(caller.AccountId, out var accountId) ? accountId : null;

    /// <summary>
    /// No session, or a service token — which the route's own policy has already refused, so this is the belt the
    /// facade wears anyway. A 404, because a check-in of nobody's is a record that does not exist.
    /// </summary>
    private static OperationError NoAccount() => OperationError.Of(
        CommunityErrorCodes.MadeItRecipeNotFound, "There is no such recipe.");
}

internal sealed class CommunityPictureFacade(
    ICommunityPictureProjectionBusiness pictures) : ICommunityPictureFacade
{
    public Task<bool> ApplyReadyPictureAsync(
        MediaReadyV1 picture, DateTimeOffset occurredAt, CancellationToken cancellationToken) =>
        pictures.ApplyAsync(picture, occurredAt, cancellationToken);
}


/// <summary>
/// A cook's public profile, for any visitor (<c>/api/v1/profiles</c>, CM-08, RP.3.9). Anonymous: a published profile
/// is public content.
/// </summary>
/// <remarks>
/// <para>
/// The profile page reads this when it renders, and a slow Community renders the page's own error state rather than
/// nothing (<c>.claude/rules/seo-ssr.md</c>). <b>Only what the account chose to make public is in the answer</b>: the
/// name, sentence and picture a moderator passed, and public content only in the three sections. There is no email
/// address, no account id, no household, no diet and no platform role in the shape it answers, so none can travel in
/// it.
/// </para>
/// <para>
/// A handle with no published profile behind it answers <c>community.profile.not_found</c>, whatever the reason —
/// nobody has taken it, a moderator has not read it yet, a moderator refused it, or the account is gone.
/// </para>
/// </remarks>
public interface IPublicProfileFacade
{
    /// <summary>A cook's profile and the first page of each of its sections.</summary>
    Task<OperationResult<PublicProfileServiceModel>> ReadAsync(string? handle, CancellationToken cancellationToken);

    /// <summary>One page of its recipes, newest first.</summary>
    Task<OperationResult<ProfileRecipesServiceModel>> ReadRecipesAsync(
        string? handle, string? cursor, int? limit, CancellationToken cancellationToken);

    /// <summary>One page of its published reviews, most recently published first.</summary>
    Task<OperationResult<ProfileReviewsServiceModel>> ReadReviewsAsync(
        string? handle, string? cursor, int? limit, CancellationToken cancellationToken);

    /// <summary>One page of its published check-ins, most recently published first.</summary>
    Task<OperationResult<ProfileMadeItsServiceModel>> ReadMadeItsAsync(
        string? handle, string? cursor, int? limit, CancellationToken cancellationToken);
}

/// <summary>
/// The signed-in account's own profile (<c>/api/v1/me/profile</c>, CM-08, RP.3.9): read it, and replace it.
/// </summary>
/// <remarks>
/// <para>
/// The account is the session's, read from the gateway's user token and never from a body, a query string or a
/// header (<c>.claude/rules/tenancy.md</c>, "Resolution"); a service token is refused, because no service is a cook.
/// </para>
/// <para>
/// <b>Nothing here publishes anything.</b> A new name, sentence or picture is a reading for a moderator, and until
/// one has been passed there is no public page at all (the owner's decision for RP.3.9). There is no operation on
/// this route that writes <c>published</c>, which is what makes the restriction a property of the API rather than a
/// rule to remember.
/// </para>
/// </remarks>
public interface IMyProfileFacade
{
    /// <summary>This account's profile, or the empty answer when it has none.</summary>
    Task<OperationResult<MyProfileServiceModel>> ReadAsync(CancellationToken cancellationToken);

    /// <summary>Replaces this account's profile, name, sentence and picture and all.</summary>
    Task<OperationResult<MyProfileServiceModel>> WriteAsync(
        WriteProfileViewModel input, CancellationToken cancellationToken);
}

internal sealed class PublicProfileFacade(IProfileBusiness profiles, ICurrentCaller caller) : IPublicProfileFacade
{
    public Task<OperationResult<PublicProfileServiceModel>> ReadAsync(
        string? handle, CancellationToken cancellationToken) =>
        profiles.ReadAsync(handle, CommunityReaders.Of(caller), cancellationToken);

    public Task<OperationResult<ProfileRecipesServiceModel>> ReadRecipesAsync(
        string? handle, string? cursor, int? limit, CancellationToken cancellationToken) =>
        profiles.ReadRecipesAsync(handle, cursor, limit, CommunityReaders.Of(caller), cancellationToken);

    public Task<OperationResult<ProfileReviewsServiceModel>> ReadReviewsAsync(
        string? handle, string? cursor, int? limit, CancellationToken cancellationToken) =>
        profiles.ReadReviewsAsync(handle, cursor, limit, CommunityReaders.Of(caller), cancellationToken);

    public Task<OperationResult<ProfileMadeItsServiceModel>> ReadMadeItsAsync(
        string? handle, string? cursor, int? limit, CancellationToken cancellationToken) =>
        profiles.ReadMadeItsAsync(handle, cursor, limit, CommunityReaders.Of(caller), cancellationToken);
}

/// <summary>
/// Who is reading a public page (CM-13, RP.3.10): the session's account, or nobody.
/// </summary>
/// <remarks>
/// <para>
/// The account is the gateway's user token's and never a request field (<c>.claude/rules/tenancy.md</c>,
/// "Resolution"). An anonymous caller is nobody — and so is the <b>SSR host</b>, which renders every public page
/// without a session, which is what keeps that page identical for every visitor and cacheable at a shared layer
/// (<c>.claude/rules/gateway.md</c>). A block therefore shows its effect when the browser reads for itself: the
/// signed-in recipe page re-reads its reviews and its gallery after it hydrates, as its personal panels already do.
/// </para>
/// <para>
/// A service token is nobody too: no service is a reader, and a block is a person's setting.
/// </para>
/// </remarks>
internal static class CommunityReaders
{
    public static Guid? Of(ICurrentCaller caller)
    {
        ArgumentNullException.ThrowIfNull(caller);

        return caller.IsUser && Guid.TryParse(caller.AccountId, out var accountId) ? accountId : null;
    }
}

internal sealed class MyProfileFacade(
    IProfileBusiness profiles, ICurrentCaller caller, IAnalyticsLog analytics) : IMyProfileFacade
{
    public async Task<OperationResult<MyProfileServiceModel>> ReadAsync(CancellationToken cancellationToken) =>
        Account() is { } accountId
            ? await profiles.ReadForAccountAsync(accountId, cancellationToken).ConfigureAwait(false)
            : NoAccount();

    public async Task<OperationResult<MyProfileServiceModel>> WriteAsync(
        WriteProfileViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (Account() is not { } accountId)
        {
            return NoAccount();
        }

        var result = await profiles.WriteAsync(accountId, input, cancellationToken).ConfigureAwait(false);

        // One profile written, and only when it was: a refused request did nothing worth measuring
        // (.claude/rules/analytics.md). Whether there is a sentence and whether there is a picture — never the
        // sentence, the name or the handle, which no field of any kind could hold, and a handle is as much a name as
        // a name is. Anonymous, because Community has not declared that it erases its funnel rows
        // (ErasesAnalyticsAccounts, PC-82).
        if (result.Succeeded)
        {
            analytics.Record(AnalyticsEventNames.ProfileSaved, fields =>
            {
                fields
                    .Flag("hasText", !string.IsNullOrWhiteSpace(input.Bio))
                    .Flag("hasPicture", input.PictureAssetId is not null);

                // Only where the write said so: a request that left it out kept what the profile had, and recording
                // the kept value would read as a choice nobody made (CM-13, RP.3.10).
                if (!string.IsNullOrWhiteSpace(input.Visibility))
                {
                    fields.Choice("visibility", input.Visibility.Trim());
                }
            });
        }

        return result;
    }

    /// <summary>The session's account, or null for an anonymous caller or a service token.</summary>
    private Guid? Account() =>
        caller.IsUser && Guid.TryParse(caller.AccountId, out var accountId) ? accountId : null;

    /// <summary>
    /// No session, or a service token — which the route's own policy has already refused, so this is the belt the
    /// facade wears anyway. A 404, because a profile of nobody's is a record that does not exist.
    /// </summary>
    private static OperationError NoAccount() => OperationError.Of(
        CommunityErrorCodes.ProfileNotFound, "There is no such profile.");
}

/// <summary>
/// The signed-in account's own reports (<c>/api/v1/me/reports</c>, CM-13, RP.3.10): send one, and read what it has
/// sent.
/// </summary>
/// <remarks>
/// <para>
/// The account is the session's, read from the gateway's user token and never from a body, a query string or a
/// header (<c>.claude/rules/tenancy.md</c>, "Resolution"); a service token is refused, because no service reports
/// anything.
/// </para>
/// <para>
/// <b>Nothing here decides anything.</b> A report puts the thing it is about back in front of a moderator and says so
/// to nobody else: the answer is the same whatever the queue already holds, so a reporter cannot learn from it that
/// something was refused, that it was never public, or that somebody reported it first
/// (<c>.claude/rules/community.md</c>, "Moderation": a person makes every decision).
/// </para>
/// </remarks>
public interface IMyReportFacade
{
    /// <summary>Records this account's report of one thing.</summary>
    Task<OperationResult<MyReportServiceModel>> WriteAsync(
        WriteReportViewModel input, CancellationToken cancellationToken);

    /// <summary>One page of what this account has reported, newest first.</summary>
    Task<OperationResult<MyReportsPageServiceModel>> ReadAsync(
        string? cursor, int? limit, CancellationToken cancellationToken);
}

/// <summary>
/// The cooks the signed-in account has blocked (<c>/api/v1/me/blocks</c>, CM-13, RP.3.10).
/// </summary>
/// <remarks>
/// <para>
/// Named by a handle, which is the only public name a cook has (PC-348): the account id is resolved from a published
/// profile and never taken from the request. Blocking and unblocking are idempotent — the set is as asked, however
/// many times the request arrives.
/// </para>
/// <para>
/// <b>What a block does is hide, both ways</b> (<c>.claude/rules/community.md</c>). It moves no figure and hides no
/// recipe (PC-359), and it is not a report: a cook who should not be on PantryCooks at all is reported, and a cook
/// you would rather not read is blocked.
/// </para>
/// </remarks>
public interface IMyBlockFacade
{
    /// <summary>Blocks the cook a handle names.</summary>
    Task<OperationResult<bool>> BlockAsync(string? handle, CancellationToken cancellationToken);

    /// <summary>Unblocks them.</summary>
    Task<OperationResult<bool>> UnblockAsync(string? handle, CancellationToken cancellationToken);

    /// <summary>One page of the cooks this account blocks, newest first.</summary>
    Task<OperationResult<MyBlocksPageServiceModel>> ReadAsync(
        string? cursor, int? limit, CancellationToken cancellationToken);
}

internal sealed class MyReportFacade(
    IReportBusiness reports, ICurrentCaller caller, IAnalyticsLog analytics) : IMyReportFacade
{
    public async Task<OperationResult<MyReportServiceModel>> WriteAsync(
        WriteReportViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (Account() is not { } accountId)
        {
            return NoAccount();
        }

        var result = await reports.WriteAsync(accountId, input, cancellationToken).ConfigureAwait(false);

        // One report sent, and only when it was: a refused request did nothing worth measuring
        // (.claude/rules/analytics.md). What sort of thing and which category, both from closed lists — never the
        // note, which no field of any kind could hold, and never who was reported. Anonymous, because Community has
        // not declared that it erases its funnel rows (ErasesAnalyticsAccounts, PC-82).
        if (result.Succeeded)
        {
            analytics.Record(AnalyticsEventNames.ContentReported, fields => fields
                .Choice("subjectKind", result.Value!.SubjectKind)
                .Choice("category", result.Value!.Category));
        }

        return result;
    }

    public async Task<OperationResult<MyReportsPageServiceModel>> ReadAsync(
        string? cursor, int? limit, CancellationToken cancellationToken) =>
        Account() is { } accountId
            ? await reports.ReadAsync(accountId, cursor, limit, cancellationToken).ConfigureAwait(false)
            : NoAccount();

    /// <summary>The session's account, or null for an anonymous caller or a service token.</summary>
    private Guid? Account() =>
        caller.IsUser && Guid.TryParse(caller.AccountId, out var accountId) ? accountId : null;

    /// <summary>
    /// No session, or a service token — which the route's own policy has already refused, so this is the belt the
    /// facade wears anyway. A 404, because a report of nobody's is a record that does not exist.
    /// </summary>
    private static OperationError NoAccount() => OperationError.Of(
        CommunityErrorCodes.ReportSubjectNotFound, "There is no such thing to report.");
}

internal sealed class MyBlockFacade(
    IBlockBusiness blocks, ICurrentCaller caller, IAnalyticsLog analytics) : IMyBlockFacade
{
    public async Task<OperationResult<bool>> BlockAsync(string? handle, CancellationToken cancellationToken)
    {
        if (Account() is not { } accountId)
        {
            return NoAccount();
        }

        var result = await blocks.BlockAsync(accountId, handle, cancellationToken).ConfigureAwait(false);

        if (result.Succeeded)
        {
            analytics.Record(AnalyticsEventNames.CookBlocked, fields => fields.Choice("action", "blocked"));
        }

        return result;
    }

    public async Task<OperationResult<bool>> UnblockAsync(string? handle, CancellationToken cancellationToken)
    {
        if (Account() is not { } accountId)
        {
            return NoAccount();
        }

        var result = await blocks.UnblockAsync(accountId, handle, cancellationToken).ConfigureAwait(false);

        if (result.Succeeded)
        {
            analytics.Record(AnalyticsEventNames.CookBlocked, fields => fields.Choice("action", "unblocked"));
        }

        return result;
    }

    public async Task<OperationResult<MyBlocksPageServiceModel>> ReadAsync(
        string? cursor, int? limit, CancellationToken cancellationToken) =>
        Account() is { } accountId
            ? await blocks.ReadAsync(accountId, cursor, limit, cancellationToken).ConfigureAwait(false)
            : NoAccount();

    private Guid? Account() =>
        caller.IsUser && Guid.TryParse(caller.AccountId, out var accountId) ? accountId : null;

    private static OperationError NoAccount() => OperationError.Of(
        CommunityErrorCodes.BlockCookNotFound, "There is no such cook.");
}

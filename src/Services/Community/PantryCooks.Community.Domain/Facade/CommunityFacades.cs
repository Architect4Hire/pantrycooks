using Microsoft.Extensions.Logging;
using PantryCooks.Ai.Contracts;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Business;
using PantryCooks.Community.Domain.Data;
using PantryCooks.Community.Domain.Managers.Moderation;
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

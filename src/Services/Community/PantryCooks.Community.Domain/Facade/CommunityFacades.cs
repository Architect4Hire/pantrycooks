using Microsoft.Extensions.Logging;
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
    Task<OperationResult<ModerationQueueServiceModel>> ListAsync(
        string? state, string? kind, string? cursor, int? limit, CancellationToken cancellationToken);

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
        string? state, string? kind, string? cursor, int? limit, CancellationToken cancellationToken) =>
        business.ListAsync(state, kind, cursor, limit, cancellationToken);

    public Task<OperationResult<ModerationItemDetailServiceModel>> GetAsync(Guid id, CancellationToken cancellationToken) =>
        business.GetAsync(id, cancellationToken);

    public Task<OperationResult<ModerationItemDetailServiceModel>> DecideAsync(
        Guid id, DecideModerationItemViewModel input, CancellationToken cancellationToken) =>
        business.DecideAsync(id, input, cancellationToken);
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

internal sealed class CommunityErasureFacade(IModerationBusiness moderation) : ICommunityErasureFacade
{
    public Task<int> EraseAccountAsync(string accountId, CancellationToken cancellationToken) =>
        Guid.TryParse(accountId, out var account)
            ? moderation.EraseAccountAsync(account, cancellationToken)

            // An account id the producer's outbox wrote is still checked to be one (.claude/rules/messaging.md).
            : throw new ArgumentException("Not an account id.", nameof(accountId));
}

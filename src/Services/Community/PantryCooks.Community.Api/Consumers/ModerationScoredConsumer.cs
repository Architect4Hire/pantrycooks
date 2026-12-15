using PantryCooks.Ai.Contracts;
using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Community.Domain.Facade;

namespace PantryCooks.Community.Api.Consumers;

/// <summary>
/// A model has read one thing waiting in the queue and scored it (AI-07, RP.3.4). The score is stored on the item,
/// which a moderator may order the queue by.
/// </summary>
/// <remarks>
/// <para>
/// <b>It changes nothing about the item.</b> The item was waiting when the work was asked for and is waiting still;
/// the only thing that moves it is a moderator's decision (<c>.claude/rules/community.md</c>, "Moderation": AI
/// pre-scoring orders and flags the queue, and it never publishes or removes anything).
/// </para>
/// <para>
/// Run inside the consumer host's transaction with the inbox row, so a duplicate delivery never reaches it. An answer
/// Community cannot place — the item is gone, or it has been queued again since and is waiting for a newer reading —
/// is completed rather than retried: it is about words nobody is waiting on an answer about any more.
/// </para>
/// </remarks>
internal sealed class ModerationScoredConsumer(IModerationScoringFacade scoring)
    : IIntegrationMessageHandler<ModerationScoredV1>
{
    public Task HandleAsync(ModerationScoredV1 message, MessageContext context, CancellationToken cancellationToken) =>
        scoring.ScoreAsync(message, cancellationToken);
}

/// <summary>
/// The AI service could not do a piece of work Community asked for (AI-07, RP.3.4). The item's score reads
/// <c>unavailable</c>, so a moderator is told rather than shown an absence that looks like a clean score.
/// </summary>
/// <remarks>
/// <para>
/// Community does not ask again. A failure the AI service called retryable is one <em>it</em> could be asked again
/// about, and nothing here decides to spend a platform allowance a second time on a title; a moderator reads the item
/// either way, which is what the queue is for.
/// </para>
/// <para>
/// The subscription is filtered to the event rather than to the kind, so another capability's failure may be
/// delivered here once one exists. One naming a kind that is not this capability's, or a task Community never chose,
/// is completed and ignored (<c>.claude/rules/messaging.md</c>: a consumer ignores what it does not handle).
/// </para>
/// </remarks>
internal sealed class AiTaskFailedConsumer(IModerationScoringFacade scoring)
    : IIntegrationMessageHandler<AiTaskFailedV1>
{
    public Task HandleAsync(AiTaskFailedV1 message, MessageContext context, CancellationToken cancellationToken) =>
        scoring.ScoreUnavailableAsync(message, cancellationToken);
}

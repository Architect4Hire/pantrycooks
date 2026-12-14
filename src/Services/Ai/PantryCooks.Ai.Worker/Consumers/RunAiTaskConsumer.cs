using Microsoft.Extensions.Logging;
using PantryCooks.Ai.Contracts;
using PantryCooks.Ai.Domain.Facade;
using PantryCooks.Ai.Domain.Managers.Tasks;
using PantryCooks.BuildingBlocks.Messaging.Consuming;

namespace PantryCooks.Ai.Worker.Consumers;

/// <summary>
/// A service has asked for AI work (RP.3.3): the task is recorded, claimed, admitted against the account's allowance
/// and run, and the asking service is told by event how it went.
/// </summary>
/// <remarks>
/// <para>
/// <b>This is the only way AI work enters the service.</b> There is no route that starts a task, so nothing can ask
/// for AI in another account's name: the account travels on a message a producer's outbox wrote, and the facade
/// revalidates it before anything is read (<c>.claude/rules/messaging.md</c>, "Consuming").
/// </para>
/// <para>
/// <b>Nothing publishes this command yet.</b> RP.3.3 registers no capability, so every kind this consumer is sent is
/// refused by the catalogue and the task fails with <c>ai.task.kind_unknown</c> — the intake path is wired and has no
/// producer until RP.3.4's moderation pre-scoring. Its tests drive it the way every consumer's do, by delivering the
/// message through the real consumer host, so the path is proved before its first producer exists.
/// </para>
/// <para>
/// The consumer host runs this inside a transaction and records the message in the inbox in that same transaction, so
/// a duplicate delivery never reaches it. A retry by the asking service under the same task id is recognised by the
/// task row itself and answers from it rather than paying a provider twice.
/// </para>
/// </remarks>
internal sealed partial class RunAiTaskConsumer(IAiTaskIntakeFacade intake, ILogger<RunAiTaskConsumer> logger)
    : IIntegrationMessageHandler<RunAiTaskV1>
{
    public async Task HandleAsync(RunAiTaskV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(context);

        if (message.TaskId == Guid.Empty || string.IsNullOrWhiteSpace(message.Kind))
        {
            // A producer defect no retry will cure.
            throw new PoisonMessageException("The AI request names no task or no kind of work.");
        }

        if (!Guid.TryParse(message.AccountId, out _))
        {
            throw new PoisonMessageException("The account id in the AI request is not an account id.");
        }

        // Who asked comes from the envelope rather than the body: a body field naming the asker would be a second,
        // forgeable copy of something the transport already states.
        var result = await intake.RunAsync(message, context.Producer, cancellationToken).ConfigureAwait(false);

        LogRun(logger, message.TaskId, message.Kind, result.Outcome);

        if (result.Outcome is AiRunOutcome.Retry)
        {
            // Transient: a provider outage, or two runs reaching for one allowance at the same instant. Thrown so the
            // message is redelivered with the host's backoff, and Service Bus's delivery count is what eventually
            // dead-letters it. Completing it here would lose the work silently.
            throw new InvalidOperationException(
                $"The AI task {message.TaskId} could not be run now and will be delivered again.");
        }
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "An AI task ran. taskId={TaskId} kind={Kind} outcome={Outcome}")]
    private static partial void LogRun(ILogger logger, Guid taskId, string kind, AiRunOutcome outcome);
}

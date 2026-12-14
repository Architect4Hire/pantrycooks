using PantryCooks.Ai.Contracts;
using PantryCooks.Ai.Domain.Business;
using PantryCooks.Ai.Domain.Managers.Metering;
using PantryCooks.Ai.Domain.Managers.Tasks;
using PantryCooks.BuildingBlocks.Results;

namespace PantryCooks.Ai.Domain.Facade;

/// <summary>
/// An account's own view of its AI allowance (<c>/api/v1/me/ai/allowance</c>). The account comes from the session
/// only (<c>.claude/rules/tenancy.md</c>, "Resolution"); nothing here takes one from a request.
/// </summary>
public interface IAiAllowanceFacade
{
    /// <summary>
    /// What is left of this period's allowance, for the account the session names. Opening a period on the first read
    /// of it is deliberate: a cook who has never used AI still gets a figure rather than an empty answer.
    /// </summary>
    Task<OperationResult<AiAllowanceServiceModel>> GetAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Where work enters the AI service: the <c>ai-requests</c> consumer's boundary, never a route of its own.
/// </summary>
/// <remarks>
/// A service asks for AI work by sending a command to the queue, so nothing can ask in another account's name through
/// an HTTP body — the account travels on a message a producer's outbox wrote, and is revalidated here
/// (<c>.claude/rules/messaging.md</c>, "Consuming").
/// </remarks>
public interface IAiTaskIntakeFacade
{
    /// <summary>
    /// Records the task and runs it. The answer is what the consumer does with the message: complete it, or let it be
    /// redelivered.
    /// </summary>
    /// <param name="message">The command, as the producer wrote it.</param>
    /// <param name="requestedByService">The envelope's <c>Producer</c>: who asked.</param>
    /// <param name="cancellationToken">The token.</param>
    Task<AiRunResult> RunAsync(
        RunAiTaskV1 message, string requestedByService, CancellationToken cancellationToken);
}

/// <summary>The hold-expiry sweep's boundary (RP.3.3).</summary>
/// <remarks>
/// A hold whose run died would otherwise stand until its period closed, and an account would be refused work it had
/// allowance for. The sweep is what makes a crash cost nothing.
/// </remarks>
public interface IAiMaintenanceFacade
{
    /// <summary>
    /// Releases every hold whose lease has lapsed, a bounded page at a time, and answers how many it released.
    /// </summary>
    Task<int> ReleaseExpiredHoldsAsync(CancellationToken cancellationToken);
}

/// <summary>The AI service's part of an account's deletion (PC-53).</summary>
public interface IAiErasureFacade
{
    /// <summary>
    /// Deletes everything the <c>ai</c> schema holds about the account — its allowance, periods, holds, tasks and call
    /// records — and publishes the AI service's answer in the rows' own transaction. Answers how many rows went.
    /// </summary>
    Task<int> EraseAccountAsync(string accountId, CancellationToken cancellationToken);
}

internal sealed class AiAllowanceFacade(IAiMeteringBusiness business) : IAiAllowanceFacade
{
    public Task<OperationResult<AiAllowanceServiceModel>> GetAsync(CancellationToken cancellationToken) =>
        business.ReadAllowanceAsync(cancellationToken);
}

internal sealed class AiTaskIntakeFacade(IAiTaskBusiness business) : IAiTaskIntakeFacade
{
    public Task<AiRunResult> RunAsync(
        RunAiTaskV1 message, string requestedByService, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentException.ThrowIfNullOrWhiteSpace(requestedByService);

        // An account id a producer's outbox wrote is still checked to be one (.claude/rules/messaging.md).
        if (!Guid.TryParse(message.AccountId, out var account))
        {
            throw new ArgumentException("Not an account id.", nameof(message));
        }

        return business.RunAsync(message, account, requestedByService, cancellationToken);
    }
}

internal sealed class AiMaintenanceFacade(IAiMeteringBusiness business) : IAiMaintenanceFacade
{
    public Task<int> ReleaseExpiredHoldsAsync(CancellationToken cancellationToken) =>
        business.ReleaseExpiredHoldsAsync(cancellationToken);
}

internal sealed class AiErasureFacade(IAiTaskBusiness business) : IAiErasureFacade
{
    public Task<int> EraseAccountAsync(string accountId, CancellationToken cancellationToken) =>
        Guid.TryParse(accountId, out var account)
            ? business.EraseAccountAsync(account, cancellationToken)
            : throw new ArgumentException("Not an account id.", nameof(accountId));
}

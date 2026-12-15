using Microsoft.Extensions.Logging;
using PantryCooks.Ai.Contracts;
using PantryCooks.Ai.Domain.Data;
using PantryCooks.Ai.Domain.Gateways;
using PantryCooks.Ai.Domain.Managers;
using PantryCooks.Ai.Domain.Managers.Envelope;
using PantryCooks.Ai.Domain.Managers.Metering;
using PantryCooks.Ai.Domain.Managers.Output;
using PantryCooks.Ai.Domain.Managers.Prompts;
using PantryCooks.Ai.Domain.Managers.Tasks;
using PantryCooks.BuildingBlocks.Time;

namespace PantryCooks.Ai.Domain.Business;

/// <summary>
/// The run pipeline (RP.3.3): what happens between a command arriving and the asking service being told.
/// </summary>
/// <remarks>
/// <para>
/// The order is the guarantee. A task is recorded, claimed under a lease, <b>admitted against the account's
/// allowance</b>, and only then handed to its capability's handler — which reaches a model through
/// <c>IAiCompletionGateway</c> and nothing else. There is no path from a command to a provider that skips the hold,
/// which is what <c>.claude/rules/ai.md</c>'s "no provider call without a metered hold" asks for.
/// </para>
/// <para>
/// It calls <see cref="IAiMeteringBusiness"/>, which is a Business calling a Business in its own service — the one
/// exception <c>.claude/rules/backend.md</c> allows, taken here because the allowance rules are the metering
/// Business's to own and copying the admission arithmetic into the run would give the platform two answers to one
/// question.
/// </para>
/// </remarks>
internal interface IAiTaskBusiness
{
    /// <summary>Records one command's task and runs it, reporting what the consumer should do with the message.</summary>
    /// <param name="message">The command, as the producer wrote it.</param>
    /// <param name="accountId">The account, revalidated from the message.</param>
    /// <param name="requestedByService">
    /// Who asked, taken from the envelope's <c>Producer</c> rather than from the body: a body field naming the asker
    /// would be a second, forgeable copy of something the transport already states.
    /// </param>
    /// <param name="cancellationToken">The token.</param>
    Task<AiRunResult> RunAsync(
        RunAiTaskV1 message, Guid accountId, string requestedByService, CancellationToken cancellationToken);

    /// <summary>Deletes everything the schema holds about one account and publishes the AI service's answer.</summary>
    Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken);
}

internal sealed partial class AiTaskBusiness(
    IAiDataLayer data,
    IAiMeteringBusiness metering,
    IAiAccountContext account,
    AiTaskCatalog catalog,
    IPromptTemplateStore templates,
    IEnumerable<IAiTaskHandler> handlers,
    IClock clock,
    ILogger<AiTaskBusiness> logger) : IAiTaskBusiness
{
    public async Task<AiRunResult> RunAsync(
        RunAiTaskV1 message, Guid accountId, string requestedByService, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        // Declared before anything is read, from the account the producer's outbox wrote and this layer revalidated.
        // The schema's query filter and its write guard follow it from here (IAiAccountContext).
        using var acting = account.ActFor(accountId);

        var task = await data.RecordTaskAsync(
            new AiTask
            {
                Id = message.TaskId,
                AccountId = accountId,
                Kind = message.Kind,
                RequestedByService = requestedByService,
                SubjectId = message.SubjectId,
                Status = AiTaskStatus.Requested,
                RequestedAt = message.RequestedAt,
                CorrelationId = Guid.CreateVersion7(),
                Version = 1,
            },
            cancellationToken).ConfigureAwait(false);

        if (task.Status is AiTaskStatus.Completed or AiTaskStatus.Failed)
        {
            // A redelivery of work already done. Completed without paying a provider again, which is the whole
            // reason the asking service chooses the id.
            return new AiRunResult(AiRunOutcome.AlreadyFinished);
        }

        var descriptor = catalog.Find(message.Kind);

        if (descriptor is null)
        {
            // Refused before a hold is taken and before a template is looked for. RP.3.3 registers no capability, so
            // every kind lands here until RP.3.4 registers the first.
            LogUnknownKind(logger, task.Id, message.Kind);

            return await FailAsync(
                task,
                null,
                AiQuotaUnit.Credits,
                [],
                new AiOutputFailure(
                    AiFailureCategory.Validation,
                    AiErrorCodes.TaskKindUnknown,
                    "this deployment does not offer that kind of AI work",
                    IsCorrectableByReprompt: false),
                cancellationToken).ConfigureAwait(false);
        }

        var claim = await data.ClaimAsync(
            task.Id,
            Guid.CreateVersion7(),
            clock.UtcNow,
            clock.UtcNow + AiTaskClaims.LeaseDuration,
            cancellationToken).ConfigureAwait(false);

        switch (claim)
        {
            case AiClaimOutcome.AlreadyFinished:
                return new AiRunResult(AiRunOutcome.AlreadyFinished);

            case AiClaimOutcome.HeldByAnother or AiClaimOutcome.Contended:
                return new AiRunResult(AiRunOutcome.Claimed);

            case AiClaimOutcome.NotFound:
                // Recorded a moment ago and gone: an erasure ran between the two. Nothing to run and nothing to say.
                return new AiRunResult(AiRunOutcome.AlreadyFinished);

            case AiClaimOutcome.Abandoned:
                return await FailAsync(
                    task,
                    null,
                    AiQuotaUnit.Credits,
                    [],
                    new AiOutputFailure(
                        AiFailureCategory.LeaseAbandoned,
                        "ai.task.abandoned",
                        "the run was claimed and abandoned more times than the attempt bound allows",
                        IsCorrectableByReprompt: false),
                    cancellationToken).ConfigureAwait(false);

            default:
                break;
        }

        var admission = await metering
            .AdmitAsync(accountId, task.Id, message.Kind, cancellationToken).ConfigureAwait(false);

        if (!admission.Admitted)
        {
            LogRefused(logger, task.Id, admission.Outcome);

            // A contended period is the one admission refusal worth another delivery: nothing is wrong with the
            // request, two runs simply reached for one allowance at the same instant.
            if (admission.Outcome is AiAdmissionOutcome.Contended)
            {
                return new AiRunResult(AiRunOutcome.Retry);
            }

            return await FailAsync(
                task,
                null,
                admission.Unit,
                [],
                new AiOutputFailure(
                    AiFailureCategory.Quota,
                    admission.ErrorCode ?? AiErrorCodes.AllowanceExhausted,
                    "the account's AI allowance for this period is spent",
                    IsCorrectableByReprompt: false),
                cancellationToken).ConfigureAwait(false);
        }

        PromptTemplate template;

        try
        {
            template = templates.Get(descriptor.PromptTemplateId);
        }
        catch (PromptTemplateException exception)
        {
            // A capability whose template is missing cannot run. The hold goes back whole: nothing was sent.
            LogTemplateMissing(logger, task.Id, descriptor.PromptTemplateId, exception.Message);

            return await FailAsync(
                task,
                admission.HoldId,
                admission.Unit,
                [],
                new AiOutputFailure(
                    AiFailureCategory.TemplateUnavailable,
                    "ai.template.unavailable",
                    "the prompt this capability needs is not loaded",
                    IsCorrectableByReprompt: false),
                cancellationToken).ConfigureAwait(false);
        }

        var handler = handlers.FirstOrDefault(candidate =>
            string.Equals(candidate.Kind, message.Kind, StringComparison.Ordinal));

        if (handler is null)
        {
            // Declared in the catalogue with no handler registered. Startup refuses this, so reaching it means a
            // deployment was assembled in a way the guard did not see.
            return await FailAsync(
                task,
                admission.HoldId,
                admission.Unit,
                [],
                new AiOutputFailure(
                    AiFailureCategory.Validation,
                    AiErrorCodes.TaskKindUnknown,
                    "this deployment offers that kind of AI work but has nothing registered to do it",
                    IsCorrectableByReprompt: false),
                cancellationToken).ConfigureAwait(false);
        }

        var context = new AiTaskExecutionContext(
            task.Id, message.Kind, PromptOwnerKey.Account(accountId), message.SubjectId, task.CorrelationId, template);

        AiTaskHandlerOutcome outcome;

        try
        {
            outcome = await handler.HandleAsync(context, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The host is stopping. Left for the redelivery to run rather than failed: the asking service is owed an
            // answer about the work, not about this process's shutdown.
            throw;
        }
        catch (AiProviderNotConfiguredException)
        {
            // A development host with no model deployment. It could never have succeeded, so it is a failure the
            // asking service is told about rather than an exception that rolls the run back and is redelivered ten
            // times into the dead-letter queue with nobody told anything (found by both reviews).
            LogNotConfigured(logger, task.Id);

            return await FailAsync(
                task,
                admission.HoldId,
                admission.Unit,
                [],
                new AiOutputFailure(
                    AiFailureCategory.NotConfigured,
                    "ai.provider.not_configured",
                    "this deployment has no model configured, so the work could not be done",
                    IsCorrectableByReprompt: false),
                cancellationToken).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Any failure of a capability's own code is the task's failure, not the host's.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            // A handler that threw has told nobody anything: its attempts are lost, the hold stands, and without this
            // the exception leaves the run, rolls back the transaction and is redelivered until it dead-letters —
            // with the cook still waiting. The task fails instead, and the asking service is told.
            //
            // The attempts are genuinely gone: they were the handler's to report, and a thrown handler reported
            // nothing. The hold is settled at nothing rather than left standing, which is the honest answer when
            // nothing can say what was spent.
            LogHandlerThrew(logger, task.Id, exception);

            return await FailAsync(
                task,
                admission.HoldId,
                admission.Unit,
                [],
                new AiOutputFailure(
                    AiFailureCategory.Provider,
                    "ai.task.handler_failed",
                    "the capability could not complete the work",
                    IsCorrectableByReprompt: true),
                cancellationToken).ConfigureAwait(false);
        }

        var calls = Charge(task, message.Kind, admission.Unit, outcome.Attempts);

        return outcome.Succeeded
            ? await CompleteAsync(task, admission, outcome.Provenance!, calls, outcome.Result, cancellationToken)
                .ConfigureAwait(false)
            : await FailAsync(task, admission.HoldId, admission.Unit, calls, outcome.Failure!, cancellationToken)
                .ConfigureAwait(false);
    }

    public Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
        data.EraseAccountAsync(accountId, cancellationToken);

    /// <summary>
    /// Turns the gateway's attempts into the rows the period is charged from, pricing each by what the provider
    /// reported and by the configured rates.
    /// </summary>
    /// <remarks>
    /// The charge is worked out here, in Business, because it is a domain calculation over configuration — the same
    /// reason scaling and nutrition arithmetic are not a model's (<c>.claude/rules/ai.md</c>). An attempt whose usage
    /// the provider did not report, or whose model nobody rated, is charged the configured estimate rather than
    /// nothing: an unknown cost is not a free one.
    /// </remarks>
    private List<AiCallRecord> Charge(
        AiTask task, string kind, AiQuotaUnit unit, IReadOnlyList<AiAttemptRecord> attempts) =>
        [.. attempts.Select(attempt =>
        {
            // An attempt that never left for a provider costs nothing (PC-278). Its record is still written, because
            // a shed call is something an operator needs to see; it is simply not charged.
            var charge = metering.ChargeFor(
                unit, kind, attempt.ModelName, attempt.InputTokens, attempt.OutputTokens, attempt.ReachedProvider);

            return new AiCallRecord
            {
                Id = Guid.CreateVersion7(),
                AccountId = task.AccountId,
                TaskId = task.Id,
                AttemptNumber = attempt.AttemptNumber,
                ProviderName = attempt.ProviderName,
                ModelName = attempt.ModelName,
                ModelDeployment = attempt.ModelDeployment,
                PromptTemplateId = attempt.PromptTemplateId,
                PromptTemplateVersion = attempt.PromptTemplateVersion,
                PromptBodyChecksum = attempt.PromptBodyChecksum,
                StartedAt = attempt.StartedAt,
                CompletedAt = attempt.CompletedAt,
                LatencyMilliseconds = attempt.LatencyMilliseconds,
                InputTokens = attempt.InputTokens,
                OutputTokens = attempt.OutputTokens,
                Charged = charge.Charged,
                ChargedFromEstimate = charge.FromEstimate,
                SafetyBlocked = attempt.SafetyBlocked,
                FailureCategory = attempt.FailureCategory,
                FailureSummary = attempt.FailureSummary,
                CorrelationId = attempt.CorrelationId,
                WasSchemaCorrection = attempt.WasSchemaCorrection,
            };
        })];

    private async Task<AiRunResult> CompleteAsync(
        AiTask task,
        AiAdmission admission,
        Managers.Generated.AiProvenance provenance,
        IReadOnlyList<AiCallRecord> calls,
        BuildingBlocks.Messages.IIntegrationEvent? result,
        CancellationToken cancellationToken)
    {
        task.Status = AiTaskStatus.Completed;
        task.CompletedAt = clock.UtcNow;
        task.LeaseToken = null;
        task.LeaseExpiresAt = null;
        task.ModelName = provenance.ModelName;
        task.PromptTemplateId = provenance.PromptTemplateId;
        task.PromptTemplateVersion = provenance.PromptTemplateVersion;
        task.PromptBodyChecksum = provenance.PromptBodyChecksum;
        task.WasCorrected = provenance.WasCorrected;
        task.Version++;

        await data.FinishAsync(
            new AiRunCompletion(
                task, calls, admission.HoldId, calls.Sum(call => call.Charged), Completed: true, null,
                IsRetryable: false, result),
            cancellationToken).ConfigureAwait(false);

        return new AiRunResult(AiRunOutcome.Completed);
    }

    private async Task<AiRunResult> FailAsync(
        AiTask task,
        Guid? holdId,
        AiQuotaUnit unit,
        IReadOnlyList<AiCallRecord> calls,
        AiOutputFailure failure,
        CancellationToken cancellationToken)
    {
        _ = unit;

        task.Status = AiTaskStatus.Failed;
        task.CompletedAt = clock.UtcNow;
        task.LeaseToken = null;
        task.LeaseExpiresAt = null;
        task.FailureCategory = failure.Category;
        task.FailureReason = failure.ReasonCode;
        task.FailureSummary = failure.StoredSummary;
        task.Version++;

        // A failure that reached no provider costs nothing: the hold goes back whole rather than being settled at an
        // estimate for a call nobody made.
        var charge = calls.Sum(call => call.Charged);

        await data.FinishAsync(
            new AiRunCompletion(
                task, calls, holdId, charge, Completed: false, failure.ReasonCode,
                IsRetryable: failure.IsCorrectableByReprompt),
            cancellationToken).ConfigureAwait(false);

        return new AiRunResult(AiRunOutcome.Failed, failure);
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "An AI task named a kind this deployment does not offer. taskId={TaskId} kind={Kind}")]
    private static partial void LogUnknownKind(ILogger logger, Guid taskId, string kind);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "An AI run was not admitted. taskId={TaskId} outcome={Outcome}")]
    private static partial void LogRefused(ILogger logger, Guid taskId, AiAdmissionOutcome outcome);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "An AI capability's prompt template is not loaded. taskId={TaskId} template={TemplateId} reason={Reason}")]
    private static partial void LogTemplateMissing(ILogger logger, Guid taskId, string templateId, string reason);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "An AI capability threw, and the task was failed rather than left unanswered. taskId={TaskId}")]
    private static partial void LogHandlerThrew(ILogger logger, Guid taskId, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "An AI run reached a host with no model configured. taskId={TaskId}")]
    private static partial void LogNotConfigured(ILogger logger, Guid taskId);
}

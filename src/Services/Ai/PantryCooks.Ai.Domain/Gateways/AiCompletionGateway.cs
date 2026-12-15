using System.Diagnostics;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PantryCooks.Ai.Domain.Managers.Output;
using PantryCooks.BuildingBlocks.Time;
using Polly.CircuitBreaker;
using Polly.Registry;
using Polly.Timeout;

namespace PantryCooks.Ai.Domain.Gateways;

/// <summary>Sends one assembled prompt to a model and returns a validated answer or a classified failure.</summary>
public interface IAiCompletionGateway
{
    Task<AiCompletionOutcome<TDocument>> CompleteAsync<TDocument>(
        AiCompletionRequest<TDocument> request, CancellationToken cancellationToken)
        where TDocument : class;
}

/// <summary>
/// The only place a model is actually called. Times it, classifies what came back, retries what is worth retrying and
/// nothing else, and records one attempt per call.
/// </summary>
/// <remarks>
/// <para>
/// A Gateway by <c>.claude/rules/backend.md</c>'s definition: an external call, no product decisions. It does not
/// decide what to ask for, what to do with the answer, or whether an answer is acceptable. It decides how many times
/// to ask and what to write down. A capability never calls <see cref="IChatClient"/> itself
/// (<c>.claude/rules/ai.md</c>), and <c>AiBoundaryTests</c> fails a capability that does.
/// </para>
/// <para>
/// <b>Two retry mechanisms, deliberately distinct.</b> Transport failures go through the resilience pipeline —
/// timeout, jittered backoff, circuit breaker — built by the host. A <em>schema</em> failure is different: the
/// provider answered, the answer was unusable, and asking again identically would produce the same thing. That gets
/// exactly one corrective attempt, carrying the reason, and is counted as its own attempt record so the provenance
/// says the answer was corrected.
/// </para>
/// <para>
/// <b>Nothing here logs content.</b> Not the envelope, not the response, not a failing value. The envelope is logged
/// through <c>Describe()</c>, which carries segment names, trust levels and sizes.
/// </para>
/// </remarks>
internal sealed partial class AiCompletionGateway(
    IChatClient chatClient,
    IAiFailureClassifier classifier,
    IClock clock,
    ResiliencePipelineProvider<string> pipelines,
    IOptions<AiGatewayOptions> options,
    ILogger<AiCompletionGateway> logger) : IAiCompletionGateway
{
    /// <summary>An answer the provider stopped at the output ceiling. Correctable: asked again, it can be shorter.</summary>
    private static readonly AiOutputFailure Truncated = new(
        AiFailureCategory.OutputSchemaInvalid,
        AiOutputReason.Truncated,
        "the reply was cut off at the length limit before it was complete; give a complete answer, more briefly",
        IsCorrectableByReprompt: true);

    private AiGatewayOptions Options => options.Value;

    public async Task<AiCompletionOutcome<TDocument>> CompleteAsync<TDocument>(
        AiCompletionRequest<TDocument> request, CancellationToken cancellationToken)
        where TDocument : class
    {
        ArgumentNullException.ThrowIfNull(request);

        var attempts = new List<AiAttemptRecord>();
        var messages = InitialMessages(request);

        // The task's output ceiling, on every attempt including the correction. Deployment configuration only:
        // nothing on the request can raise it.
        var chatOptions = new ChatOptions { MaxOutputTokens = Options.MaxOutputTokensFor(request.Kind) };

        LogStarting(
            logger, request.CorrelationId, request.PromptTemplateId, request.PromptTemplateVersion,
            request.Envelope.Describe());

        // Bounded by construction: one ask, plus at most one correction. The transport retries live inside the
        // pipeline and do not multiply with this loop.
        for (var attemptNumber = 1; attemptNumber <= Options.MaxSchemaCorrections + 1; attemptNumber++)
        {
            var wasCorrection = attemptNumber > 1;
            var (record, response, failure) = await AttemptAsync(
                request, messages, chatOptions, attemptNumber, wasCorrection, cancellationToken).ConfigureAwait(false);

            attempts.Add(record);

            if (failure is not null)
            {
                return new AiCompletionOutcome<TDocument> { Failure = failure, Attempts = attempts };
            }

            AiOutputFailure invalid;

            // Cut off at the ceiling: what came back is the front of an answer, and a validator that happened to
            // accept it would be accepting less than the model meant to say. So it is never parsed, only corrected.
            if (response!.FinishReason == ChatFinishReason.Length)
            {
                invalid = Truncated;
            }
            else
            {
                AiOutputValidationOutcome<TDocument> validation;

                try
                {
                    validation = request.Validate(response.Text, request.ExpectedSchemaVersion);
                }
#pragma warning disable CA1031 // A validator that threw is this attempt's failure, not the run's.
                catch (Exception exception)
#pragma warning restore CA1031
                {
                    // A validator is a capability's own code over a reply nobody controls, so it can throw on a shape
                    // its author did not expect — a field the model omitted, most of all. Before this, the exception
                    // left the gateway and the run's catch-all failed the task with **no attempts at all**: the
                    // provider had been called and billed, and the account was charged nothing (found by the
                    // AI-safety review of RP.3.4).
                    //
                    // So it is this attempt's failure. The call is recorded and charged like any other, and the one
                    // correction is spent telling the model the reply did not match the schema — which, for the only
                    // way this is reachable, is exactly what was wrong with it.
                    LogValidatorThrew(logger, request.PromptTemplateId, exception);

                    validation = AiOutputValidationOutcome<TDocument>.Failed(new AiOutputFailure(
                        AiFailureCategory.OutputSchemaInvalid,
                        AiOutputReason.ShapeInvalid,
                        "the reply did not match the schema; every field the schema declares must be present",
                        IsCorrectableByReprompt: true));
                }

                if (validation.Succeeded)
                {
                    return new AiCompletionOutcome<TDocument> { Document = validation.Document, Attempts = attempts };
                }

                invalid = validation.Failure!;
            }

            attempts[^1] = record with
            {
                FailureCategory = invalid.Category,
                FailureSummary = invalid.StoredSummary,
                SafetyBlocked = record.SafetyBlocked || invalid.Category is AiFailureCategory.SafetyBlocked,
            };

            var correctable = invalid.IsCorrectableByReprompt && attemptNumber <= Options.MaxSchemaCorrections;

            if (!correctable)
            {
                // A domain failure, or a schema failure the correction has already been spent on. Either way, asking
                // again is spending a cook's allowance on the same answer.
                LogRejected(logger, request.CorrelationId, invalid.ReasonCode, attemptNumber);

                return new AiCompletionOutcome<TDocument> { Failure = invalid, Attempts = attempts };
            }

            LogCorrecting(logger, request.CorrelationId, invalid.ReasonCode);

            // The model's own reply, then what was wrong with it. The reason code and message are ours and are already
            // sanitized; the reply is echoed back because a correction without it has no referent. A reasoning model
            // cut off before it wrote anything leaves no reply to echo, and an empty assistant turn is one a provider
            // may refuse, so the correction then stands alone.
            if (!string.IsNullOrEmpty(response.Text))
            {
                messages.Add(new ChatMessage(ChatRole.Assistant, response.Text));
            }

            messages.Add(new ChatMessage(ChatRole.User, CorrectionMessage(invalid)));
        }

        // Unreachable: the loop returns on success and on every failure. Present so a future change to the bound fails
        // here rather than returning an outcome with no result.
        throw new InvalidOperationException("The completion loop ended without an outcome.");
    }

    private async Task<(AiAttemptRecord Record, ChatResponse? Response, AiOutputFailure? Failure)> AttemptAsync<TDocument>(
        AiCompletionRequest<TDocument> request,
        List<ChatMessage> messages,
        ChatOptions chatOptions,
        int attemptNumber,
        bool wasCorrection,
        CancellationToken cancellationToken)
        where TDocument : class
    {
        var startedAt = clock.UtcNow;
        var elapsed = Stopwatch.StartNew();

        try
        {
            var pipeline = pipelines.GetPipeline(Options.ResiliencePipelineKey);

            var response = await pipeline.ExecuteAsync(
                async token => await SendAsync(messages, chatOptions, token, cancellationToken).ConfigureAwait(false),
                cancellationToken).ConfigureAwait(false);

            elapsed.Stop();

            return (Record(request, attemptNumber, wasCorrection, startedAt, elapsed, response, null), response, null);
        }
        catch (Exception exception) when (exception is not AiProviderNotConfiguredException)
        {
            elapsed.Stop();

            // A transient failure that exhausted the pipeline arrives wrapped; an open circuit arrives as Polly's own
            // type. Everything else is classified directly.
            var classification = exception switch
            {
                AiTransientFailureException transient => transient.Classification,

                // The per-attempt deadline, enforced by the pipeline. Named explicitly because it does not derive
                // from OperationCanceledException, so the classifier would otherwise call it a generic provider
                // fault. Not transient here: the pipeline has already spent its retries on it.
                TimeoutRejectedException => new AiFailureClassification(
                    AiFailureCategory.Timeout, false, null, "The provider did not answer within the attempt timeout."),

                // Shed before anything was sent, which is the one provider failure an account does not pay for.
                BrokenCircuitException => new AiFailureClassification(
                    AiFailureCategory.Provider, false, null, "The provider is failing and calls are being shed.")
                {
                    ReachedProvider = false,
                },

                _ => classifier.Classify(exception, cancellationToken),
            };

            LogAttemptFailed(logger, request.CorrelationId, attemptNumber, classification.Category);

            var record = Record(request, attemptNumber, wasCorrection, startedAt, elapsed, null, classification);

            return (
                record,
                null,
                new AiOutputFailure(
                    classification.Category,
                    $"ai.provider.{classification.Category}".ToLowerInvariant(),
                    classification.Summary,
                    classification.IsTransient));
        }
    }

    /// <summary>
    /// Raises a transient failure as <see cref="AiTransientFailureException"/> so the pipeline retries it, and lets
    /// everything else straight out so it does not.
    /// </summary>
    /// <remarks>
    /// Classifying <em>inside</em> the pipeline is what makes "never retry a nontransient failure" true. If the
    /// pipeline saw raw provider exceptions it would retry a safety block and a malformed request alongside a dropped
    /// connection, because at that level they are indistinguishable.
    /// </remarks>
    private async Task<ChatResponse> SendAsync(
        List<ChatMessage> messages,
        ChatOptions chatOptions,
        CancellationToken pipelineToken,
        CancellationToken callerToken)
    {
        try
        {
            return await chatClient.GetResponseAsync(messages, chatOptions, pipelineToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not AiProviderNotConfiguredException)
        {
            var classification = classifier.Classify(exception, callerToken);

            if (classification.IsTransient)
            {
                throw new AiTransientFailureException(classification, exception);
            }

            throw;
        }
    }

    private AiAttemptRecord Record<TDocument>(
        AiCompletionRequest<TDocument> request,
        int attemptNumber,
        bool wasCorrection,
        DateTimeOffset startedAt,
        Stopwatch elapsed,
        ChatResponse? response,
        AiFailureClassification? classification)
        where TDocument : class =>
        new()
        {
            AttemptNumber = attemptNumber,
            ProviderName = Options.ProviderName,
            ModelName = response?.ModelId ?? Options.ModelName,
            ModelDeployment = Options.ModelDeployment,
            PromptTemplateId = request.PromptTemplateId,
            PromptTemplateVersion = request.PromptTemplateVersion,
            PromptBodyChecksum = request.PromptBodyChecksum,
            StartedAt = startedAt,
            CompletedAt = startedAt.AddMilliseconds(elapsed.Elapsed.TotalMilliseconds),
            LatencyMilliseconds = (int)elapsed.Elapsed.TotalMilliseconds,
            InputTokens = (int?)response?.Usage?.InputTokenCount,
            OutputTokens = (int?)response?.Usage?.OutputTokenCount,
            ReachedProvider = classification?.ReachedProvider ?? true,
            SafetyBlocked = classification?.Category is AiFailureCategory.SafetyBlocked,
            FailureCategory = classification?.Category,
            FailureSummary = AiOutputFailure.Bounded(classification?.Summary),
            CorrelationId = request.CorrelationId,
            WasSchemaCorrection = wasCorrection,
        };

    /// <summary>The opening two messages: instructions in the system role, data in the user role.</summary>
    private static List<ChatMessage> InitialMessages<TDocument>(AiCompletionRequest<TDocument> request)
        where TDocument : class =>
        [
            new(ChatRole.System, request.Envelope.SystemMessage),
            new(ChatRole.User, request.Envelope.UserMessage),
        ];

    /// <summary>The corrective turn. Names what was wrong using our own sanitized message, and restates the contract.</summary>
    private static string CorrectionMessage(AiOutputFailure failure) =>
        $"""
        That reply could not be accepted: {failure.Message} ({failure.ReasonCode})

        Reply again with one JSON document matching the OUTPUT_SCHEMA segment, and nothing else. Do not wrap it in
        prose or a code fence. The rules in the system message still apply.
        """;

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "AI completion starting. correlationId={CorrelationId} template={TemplateId}@{TemplateVersion} envelope=[{Envelope}]")]
    private static partial void LogStarting(
        ILogger logger, Guid correlationId, string templateId, string templateVersion, string envelope);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "AI output rejected and not corrected. correlationId={CorrelationId} reason={Reason} attempt={Attempt}")]
    private static partial void LogRejected(ILogger logger, Guid correlationId, string reason, int attempt);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "AI output failed its schema; asking for one correction. correlationId={CorrelationId} reason={Reason}")]
    private static partial void LogCorrecting(ILogger logger, Guid correlationId, string reason);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "AI provider attempt failed. correlationId={CorrelationId} attempt={Attempt} category={Category}")]
    private static partial void LogAttemptFailed(
        ILogger logger, Guid correlationId, int attempt, AiFailureCategory category);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "An AI output validator threw rather than refusing. template={TemplateId}")]
    private static partial void LogValidatorThrew(ILogger logger, string templateId, Exception exception);
}

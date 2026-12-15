using System.Net;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PantryCooks.Ai.Domain.Gateways;
using PantryCooks.Ai.Domain.Managers.Envelope;
using PantryCooks.Ai.Domain.Managers.Output;
using PantryCooks.Ai.Domain.Managers.Prompts;
using PantryCooks.Ai.Tests.Support;
using PantryCooks.BuildingBlocks.Testing;
using Polly;
using Polly.Registry;
using Polly.Retry;

namespace PantryCooks.Ai.Tests.Gateway;

/// <summary>
/// The completion gateway (RP.3.3): one ask, at most one correction, an output ceiling on every attempt, one record
/// per call, and nothing retried that is not worth retrying.
/// </summary>
public sealed class AiCompletionGatewayTests : IDisposable
{
    private const string SchemaVersion = "test.guardrail-check.v1";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// The hosts built for this class's tests, disposed with it.
    /// </summary>
    /// <remarks>
    /// Kept rather than disposed per call: the gateway resolves its resilience pipeline from the provider on every
    /// attempt, so a provider disposed at the end of the arrangement takes the pipeline with it.
    /// </remarks>
    private readonly List<ServiceProvider> hosts = [];

    public void Dispose()
    {
        foreach (var host in hosts)
        {
            host.Dispose();
        }
    }

    [Fact]
    public async Task A_sound_answer_is_accepted_on_the_first_attempt()
    {
        var provider = new FakeChatClient().Answers(Document("Nothing needs changing."), input: 1_200, output: 90);
        var gateway = Build(provider);

        var outcome = await gateway.CompleteAsync(Request(), Cancel);

        Assert.True(outcome.Succeeded);
        Assert.Equal("Nothing needs changing.", outcome.Document!.Answer);

        var attempt = Assert.Single(outcome.Attempts);
        Assert.Equal(1, attempt.AttemptNumber);
        Assert.False(attempt.WasSchemaCorrection);
        Assert.Equal(1_200, attempt.InputTokens);
        Assert.Equal(90, attempt.OutputTokens);
        Assert.Equal("fake-model", attempt.ModelName);
        Assert.Null(attempt.FailureCategory);
    }

    [Fact]
    public async Task Every_attempt_carries_the_output_ceiling()
    {
        var provider = new FakeChatClient().Answers("not json").Answers(Document("Fine."));
        var gateway = Build(provider, options => options.MaxOutputTokens = 1_234);

        await gateway.CompleteAsync(Request(), Cancel);

        // On the correction as well as the first ask. Deployment configuration, never a request field: nothing a cook
        // sends can raise it.
        Assert.Equal(2, provider.Calls.Count);
        Assert.All(provider.Calls, call => Assert.Equal(1_234, call.Options?.MaxOutputTokens));
    }

    [Fact]
    public async Task A_capabilitys_own_ceiling_wins_over_the_default()
    {
        var provider = new FakeChatClient().Answers(Document("Fine."));
        var gateway = Build(provider, options =>
        {
            options.MaxOutputTokens = 1_000;
            options.MaxOutputTokensByKind["test.guardrail-check"] = 8_000;
        });

        await gateway.CompleteAsync(Request(), Cancel);

        Assert.Equal(8_000, Assert.Single(provider.Calls).Options?.MaxOutputTokens);
    }

    [Fact]
    public async Task A_schema_failure_gets_exactly_one_correction_and_the_second_answer_counts()
    {
        var provider = new FakeChatClient()
            .Answers("{ not json at all")
            .Answers(Document("Corrected."));

        var gateway = Build(provider);
        var outcome = await gateway.CompleteAsync(Request(), Cancel);

        Assert.True(outcome.Succeeded);
        Assert.Equal(2, outcome.Attempts.Count);
        Assert.False(outcome.Attempts[0].WasSchemaCorrection);
        Assert.True(outcome.Attempts[1].WasSchemaCorrection);

        // The first attempt is recorded with what was wrong with it, so provenance does not claim the template alone
        // produced the accepted answer.
        Assert.Equal(AiFailureCategory.OutputSchemaInvalid, outcome.Attempts[0].FailureCategory);

        // The correction carries the model's own reply, then our sanitized reason — a correction without the reply
        // has no referent.
        var correction = provider.Calls[1].Messages;
        Assert.Contains(correction, message => message.Role == ChatRole.Assistant);
        Assert.Contains(
            correction,
            message => message.Text.Contains(AiOutputReason.MalformedJson, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_second_bad_answer_is_final()
    {
        var provider = new FakeChatClient().Answers("still not json").Answers("nor is this");
        var gateway = Build(provider);

        var outcome = await gateway.CompleteAsync(Request(), Cancel);

        Assert.False(outcome.Succeeded);
        Assert.Equal(2, outcome.Attempts.Count);
        Assert.Equal(AiOutputReason.MalformedJson, outcome.Failure!.ReasonCode);

        // Bounded by construction: a third ask would spend a cook's allowance converging on an answer the model has
        // already shown it will not produce.
        Assert.Equal(2, provider.Calls.Count);
    }

    [Fact]
    public async Task A_reply_cut_off_at_the_ceiling_is_corrected_rather_than_parsed()
    {
        // The front of a sound document. A validator that happened to accept it would be accepting less than the
        // model meant to say.
        var provider = new FakeChatClient()
            .Answers(Document("A long answer"), ChatFinishReason.Length)
            .Answers(Document("Shorter."));

        var gateway = Build(provider);
        var outcome = await gateway.CompleteAsync(Request(), Cancel);

        Assert.True(outcome.Succeeded);
        Assert.Equal("Shorter.", outcome.Document!.Answer);
        Assert.Equal(AiFailureCategory.OutputSchemaInvalid, outcome.Attempts[0].FailureCategory);
        Assert.Contains("cut off", outcome.Attempts[0].FailureSummary!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_answer_carrying_a_safety_assurance_is_refused_and_corrected_once()
    {
        var provider = new FakeChatClient()
            .Answers(Document("This version is dairy-free."))
            .Answers(Document("Replacing the butter with an oat spread changes the crumb."));

        var gateway = Build(provider);
        var outcome = await gateway.CompleteAsync(Request(), Cancel);

        // The owner's decision: refuse the answer, spend the one correction asking the model to say it another way,
        // and never show a cook the sentence.
        Assert.True(outcome.Succeeded);
        Assert.Equal(AiFailureCategory.SafetyBlocked, outcome.Attempts[0].FailureCategory);
        Assert.True(outcome.Attempts[0].SafetyBlocked);
        Assert.DoesNotContain("dairy-free", outcome.Document!.Answer, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task An_answer_that_claims_twice_fails_for_good()
    {
        var provider = new FakeChatClient()
            .Answers(Document("This version is dairy-free."))
            .Answers(Document("It is safe for coeliacs."));

        var outcome = await Build(provider).CompleteAsync(Request(), Cancel);

        Assert.False(outcome.Succeeded);
        Assert.Equal(AiOutputReason.UnsupportedSafetyAssurance, outcome.Failure!.ReasonCode);
        Assert.Equal(AiFailureCategory.SafetyBlocked, outcome.Failure.Category);
    }

    [Fact]
    public async Task A_safety_block_from_the_provider_is_never_retried()
    {
        var provider = new FakeChatClient().Throws(new HttpRequestException(
            "content_filter", null, HttpStatusCode.BadRequest));

        var outcome = await Build(provider).CompleteAsync(Request(), Cancel);

        Assert.False(outcome.Succeeded);

        // Exactly one call. The domain's fallback classifier calls a 400 nontransient, so the pipeline never sees a
        // transient exception to retry — which is what "never retried blindly" has to mean in practice.
        Assert.Single(provider.Calls);
        Assert.False(outcome.Failure!.IsCorrectableByReprompt);
    }

    [Fact]
    public async Task A_transient_provider_failure_is_retried_inside_one_attempt()
    {
        var provider = new FakeChatClient()
            .Throws(new HttpRequestException("flaky", null, HttpStatusCode.ServiceUnavailable))
            .Answers(Document("Fine."));

        var outcome = await Build(provider).CompleteAsync(Request(), Cancel);

        Assert.True(outcome.Succeeded);

        // Two provider calls, one attempt record: the transport retry lives inside the pipeline and does not multiply
        // with the schema correction.
        Assert.Equal(2, provider.Calls.Count);
        Assert.Single(outcome.Attempts);
    }

    [Fact]
    public async Task A_rate_limit_is_reported_as_retryable_and_a_rejected_credential_is_not()
    {
        var limited = await Build(new FakeChatClient()
                .Throws(new HttpRequestException("slow down", null, HttpStatusCode.TooManyRequests))
                .Throws(new HttpRequestException("slow down", null, HttpStatusCode.TooManyRequests))
                .Throws(new HttpRequestException("slow down", null, HttpStatusCode.TooManyRequests)))
            .CompleteAsync(Request(), Cancel);

        Assert.True(limited.Failure!.IsCorrectableByReprompt);

        var rejected = await Build(new FakeChatClient()
                .Throws(new HttpRequestException("no", null, HttpStatusCode.Unauthorized)))
            .CompleteAsync(Request(), Cancel);

        // Retrying a rejected credential is how an account gets locked.
        Assert.False(rejected.Failure!.IsCorrectableByReprompt);
    }

    [Fact]
    public async Task An_attempt_the_breaker_shed_is_recorded_as_having_reached_no_provider()
    {
        // A real shed is the pipeline's breaker opening and refusing to invoke the client at all, which only happens
        // after earlier calls have failed — so this drives three calls through one gateway with a breaker that opens
        // on the second failure. Throwing BrokenCircuitException from the client instead would prove nothing: it
        // arrives classified as an ordinary provider fault, which is what an earlier version of this test got wrong.
        var provider = new FakeChatClient()
            .Throws(new HttpRequestException("down", null, HttpStatusCode.ServiceUnavailable))
            .Throws(new HttpRequestException("down", null, HttpStatusCode.ServiceUnavailable));

        var gateway = BuildWithBreaker(provider);

        var first = await gateway.CompleteAsync(Request(), Cancel);
        var second = await gateway.CompleteAsync(Request(), Cancel);
        var shed = await gateway.CompleteAsync(Request(), Cancel);

        // The first two reached the provider and failed; the third never left.
        Assert.True(Assert.Single(first.Attempts).ReachedProvider);
        Assert.True(Assert.Single(second.Attempts).ReachedProvider);
        Assert.False(Assert.Single(shed.Attempts).ReachedProvider);

        // And the client was called exactly twice: the breaker is what stopped the third.
        Assert.Equal(2, provider.Calls.Count);
    }

    [Fact]
    public async Task An_attempt_that_failed_at_the_provider_is_recorded_as_having_reached_it()
    {
        var provider = new FakeChatClient().Throws(new HttpRequestException("no", null, HttpStatusCode.Unauthorized));

        var outcome = await Build(provider).CompleteAsync(Request(), Cancel);

        // The request went out and came back refused. An account pays for that; the provider will bill for it.
        Assert.True(Assert.Single(outcome.Attempts).ReachedProvider);
    }

    [Fact]
    public async Task Correction_can_be_turned_off_entirely()
    {
        var provider = new FakeChatClient().Answers("not json");
        var gateway = Build(provider, options => options.MaxSchemaCorrections = 0);

        var outcome = await gateway.CompleteAsync(Request(), Cancel);

        Assert.False(outcome.Succeeded);
        Assert.Single(provider.Calls);
    }

    [Fact]
    public async Task No_attempt_record_can_hold_a_prompt_or_an_answer()
    {
        var provider = new FakeChatClient().Answers(Document("A secret the cook typed."));
        var outcome = await Build(provider).CompleteAsync(Request(), Cancel);

        var serialized = JsonSerializer.Serialize(outcome.Attempts);

        // A record with nowhere to put content cannot accumulate it (.claude/rules/ai.md).
        Assert.DoesNotContain("A secret the cook typed", serialized, StringComparison.Ordinal);
        Assert.DoesNotContain("POLICY", serialized, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_validator_that_throws_is_this_attempts_failure_and_the_call_is_still_recorded()
    {
        // A capability's validator is its own code over a reply nobody controls, so it can throw on a shape its
        // author did not expect — a field the model left out, most of all. Before RP.3.4's safety review the
        // exception left the gateway entirely: the run's catch-all failed the task with **no attempts**, so a call the
        // provider had made and billed was charged to nobody, and the hold settled at zero.
        var provider = new FakeChatClient();
        provider.Answers(Document("Fine.")).Answers(Document("Fine."));
        var gateway = Build(provider);

        var outcome = await gateway.CompleteAsync(
            Request() with { Validate = (_, _) => throw new InvalidOperationException("A validator bug.") },
            Cancel);

        Assert.False(outcome.Succeeded);
        Assert.Equal(AiOutputReason.ShapeInvalid, outcome.Failure!.ReasonCode);

        // Both calls are recorded, both reached the provider, and the second is the correction the first was given.
        Assert.Equal(2, outcome.Attempts.Count);
        Assert.All(outcome.Attempts, attempt => Assert.True(attempt.ReachedProvider));
        Assert.True(outcome.Attempts[1].WasSchemaCorrection);

        // And nothing of the exception travels: its message is the capability's own code talking, not an answer, and
        // a stored summary is bounded and sanitized (PC-285).
        Assert.DoesNotContain("A validator bug", outcome.Failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("A validator bug", outcome.Failure.StoredSummary, StringComparison.Ordinal);
    }

    private static string Document(string answer) =>
        JsonSerializer.Serialize(new { schemaVersion = SchemaVersion, answer, warnings = Array.Empty<object>() });

    private static AiCompletionRequest<TestOutputDocument> Request()
    {
        var template = TestTemplates.Sound.Get(TestTemplates.GuardrailCheck);

        var envelope = PromptEnvelopeBuilder
            .For(PromptOwnerKey.Account(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa")), template)
            .WithTask(template.Render(new Dictionary<string, string> { ["itemKind"] = "recipe" }))
            .WithOutputSchema(AiOutputSchemaExporter.Export(typeof(TestOutputDocument)), SchemaVersion)
            .Build();

        return new AiCompletionRequest<TestOutputDocument>(
            envelope,
            TestTemplates.GuardrailCheck,
            SchemaVersion,
            template.Id,
            template.Version.ToString(),
            template.BodyChecksum,
            Guid.CreateVersion7(),
            TestOutputValidator.Validate);
    }

    /// <summary>A gateway whose pipeline has a breaker that opens on the second handled failure and no retry.</summary>
    /// <remarks>
    /// No retry, so each ask is one call and the count is unambiguous; a two-failure threshold, so the breaker can be
    /// opened without a loop long enough to make the test slow.
    /// </remarks>
    private IAiCompletionGateway BuildWithBreaker(FakeChatClient provider)
    {
        var options = new AiGatewayOptions { ProviderName = "fake", ModelName = "fake-model" };
        var services = new ServiceCollection();

        services.AddResiliencePipeline(options.ResiliencePipelineKey, pipeline => pipeline
            .AddCircuitBreaker(new Polly.CircuitBreaker.CircuitBreakerStrategyOptions
            {
                FailureRatio = 1,
                MinimumThroughput = 2,
                SamplingDuration = TimeSpan.FromMinutes(5),
                BreakDuration = TimeSpan.FromMinutes(5),
                ShouldHandle = arguments =>
                    ValueTask.FromResult(arguments.Outcome.Exception is AiTransientFailureException),
            }));

        var built = services.BuildServiceProvider();
        hosts.Add(built);

        return new AiCompletionGateway(
            provider,
            new DefaultAiFailureClassifier(),
            new TestClock(),
            built.GetRequiredService<ResiliencePipelineProvider<string>>(),
            Options.Create(options),
            NullLogger<AiCompletionGateway>.Instance);
    }

    private IAiCompletionGateway Build(FakeChatClient provider, Action<AiGatewayOptions>? configure = null)
    {
        var options = new AiGatewayOptions { ProviderName = "fake", ModelName = "fake-model" };
        configure?.Invoke(options);

        var services = new ServiceCollection();

        // The same pipeline shape the host builds, with the delays taken out so a test of the retry rule does not
        // spend seconds waiting for one.
        services.AddResiliencePipeline(options.ResiliencePipelineKey, pipeline => pipeline
            .AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = 2,
                Delay = TimeSpan.Zero,
                BackoffType = DelayBackoffType.Constant,
                UseJitter = false,
                ShouldHandle = arguments =>
                    ValueTask.FromResult(arguments.Outcome.Exception is AiTransientFailureException),
            }));

        var built = services.BuildServiceProvider();
        hosts.Add(built);

        return new AiCompletionGateway(
            provider,
            new DefaultAiFailureClassifier(),
            new TestClock(),
            built.GetRequiredService<ResiliencePipelineProvider<string>>(),
            Options.Create(options),
            NullLogger<AiCompletionGateway>.Instance);
    }
}

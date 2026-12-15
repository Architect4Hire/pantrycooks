using System.Text.Json;
using Microsoft.Extensions.AI;
using PantryCooks.Ai.Domain;
using PantryCooks.Ai.Domain.Managers.Guardrails;
using PantryCooks.Ai.Domain.Managers.Metering;
using PantryCooks.Ai.Domain.Managers.Output;
using PantryCooks.Ai.Domain.Managers.Tasks;
using PantryCooks.Ai.Tests.Support;
using PantryCooks.BuildingBlocks.Testing;
using Microsoft.EntityFrameworkCore;

namespace PantryCooks.Ai.Tests.Tasks;

/// <summary>
/// The run pipeline (RP.3.3): a command arrives, a task is recorded, a hold is taken, the capability runs, the hold
/// settles at what the calls cost, and the asking service is told.
/// </summary>
/// <remarks>
/// Driven through the real consumer host, with its inbox and its transaction, because that is how the work will
/// actually arrive. The capability is <see cref="TestTaskHandler"/>, which stands in for RP.3.4's.
/// </remarks>
public class RunPipelineTests
{
    private static readonly Guid Cook = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    [Fact]
    public async Task No_capability_is_registered_so_every_kind_is_refused_before_a_hold_is_taken()
    {
        // The AI service's shipped state in RP.3.3: the foundation, with nothing on it.
        await using var host = await AiHost.CreateAsync();

        var taskId = Guid.CreateVersion7();
        var delivered = await host.RunAsync(taskId, "moderation.score", Cook);

        Assert.Equal(DeliveryKind.Completed, delivered.Kind);

        var task = await TaskAsync(host, taskId);
        Assert.Equal(AiTaskStatus.Failed, task.Status);
        Assert.Equal(Domain.Managers.AiErrorCodes.TaskKindUnknown, task.FailureReason);

        // Refused before a hold is taken and before a template is looked for: no hold, no call, no charge.
        Assert.Empty(await HoldsAsync(host));
        Assert.Empty(host.Provider.Calls);
    }

    [Fact]
    public async Task A_run_takes_a_hold_before_the_provider_is_called_and_settles_it_at_what_the_call_cost()
    {
        await using var host = await AiHost.CreateAsync(withCapability: true);
        host.Provider.Answers(Document("Nothing needs changing."), input: 1_000_000, output: 500_000);

        var taskId = Guid.CreateVersion7();
        Assert.Equal(DeliveryKind.Completed, (await host.RunAsync(taskId, TestTaskHandler.TaskKind, Cook)).Kind);

        var task = await TaskAsync(host, taskId);
        Assert.Equal(AiTaskStatus.Completed, task.Status);

        var hold = Assert.Single(await HoldsAsync(host));
        Assert.Equal(AiHoldStatus.Settled, hold.Status);

        // Reserved for two calls at the default estimate, settled at the one call actually made. With no model rate
        // configured, that one call is charged the estimate rather than nothing.
        Assert.Equal(20m, hold.Estimate);
        Assert.Equal(10m, hold.Settled);

        var period = Assert.Single(await PeriodsAsync(host));
        Assert.Equal(0m, period.Held);
        Assert.Equal(10m, period.Spent);
        Assert.Equal(990m, period.Remaining);
    }

    [Fact]
    public async Task A_finished_run_records_one_call_per_provider_attempt_with_its_provenance()
    {
        await using var host = await AiHost.CreateAsync(withCapability: true);
        host.Provider.Answers("not json").Answers(Document("Corrected."));

        var taskId = Guid.CreateVersion7();
        await host.RunAsync(taskId, TestTaskHandler.TaskKind, Cook);

        var calls = await CallsAsync(host);

        // A corrected schema failure is two calls and two rows: an attempt marked as a correction came from the
        // template plus a message naming what was wrong, which provenance must not misreport as the template alone.
        Assert.Equal(2, calls.Count);
        Assert.False(calls[0].WasSchemaCorrection);
        Assert.True(calls[1].WasSchemaCorrection);

        var task = await TaskAsync(host, taskId);
        Assert.True(task.WasCorrected);
        Assert.Equal("fake-model", task.ModelName);
        Assert.Equal(TestTemplates.GuardrailCheck, task.PromptTemplateId);
        Assert.StartsWith("sha256:", task.PromptBodyChecksum!, StringComparison.Ordinal);

        // Both calls are charged, so an account pays for the correction it caused rather than the platform absorbing
        // it.
        Assert.Equal(20m, (await PeriodsAsync(host))[0].Spent);
    }

    [Fact]
    public async Task A_spent_allowance_refuses_the_run_and_no_provider_is_called()
    {
        await using var host = await AiHost.CreateAsync(
            withCapability: true, settings: options => options.DefaultAllowance = 5m);

        var taskId = Guid.CreateVersion7();
        await host.RunAsync(taskId, TestTaskHandler.TaskKind, Cook);

        var task = await TaskAsync(host, taskId);
        Assert.Equal(AiTaskStatus.Failed, task.Status);
        Assert.Equal(Domain.Managers.AiErrorCodes.AllowanceExhausted, task.FailureReason);

        // The rule this exists for: no provider call without a metered hold. The hold could not be taken, so the
        // provider was never reached.
        Assert.Empty(host.Provider.Calls);
        Assert.Empty(await HoldsAsync(host));
    }

    [Fact]
    public async Task A_suspended_account_is_refused_without_a_period_being_read_at_all()
    {
        await using var host = await AiHost.CreateAsync(withCapability: true);

        await host.ForAccountAsync(Cook, async context =>
        {
            context.Allowances.Add(new AiAllowance { AccountId = Cook, IsSuspended = true, UpdatedAt = host.Host.Clock.UtcNow });
            await context.SaveChangesAsync();
            return true;
        });

        var taskId = Guid.CreateVersion7();
        await host.RunAsync(taskId, TestTaskHandler.TaskKind, Cook);

        var task = await TaskAsync(host, taskId);
        Assert.Equal(Domain.Managers.AiErrorCodes.AllowanceSuspended, task.FailureReason);

        // Distinct from a spent allowance: a refusal says when it resets, and a suspension has no reset time to
        // offer, so one code could not produce both answers.
        Assert.Empty(host.Provider.Calls);
    }

    [Fact]
    public async Task A_completed_run_tells_the_asking_service_and_a_failed_one_says_why()
    {
        await using var host = await AiHost.CreateAsync(withCapability: true);
        host.Provider.Answers(Document("Fine."));

        await host.RunAsync(Guid.CreateVersion7(), TestTaskHandler.TaskKind, Cook);

        var completed = Assert.Single(await host.Host.OutboxAsync());
        Assert.Equal("Ai.AiTaskCompleted.v1", completed.EventType);
        Assert.Equal("ai-events", completed.Destination);
        Assert.Equal(Cook.ToString(), completed.AccountId);

        // The answer is not on the wire: a capability's result belongs to the service that asked for it.
        Assert.DoesNotContain("Fine.", completed.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failure_says_whether_asking_again_could_help()
    {
        await using var host = await AiHost.CreateAsync(withCapability: true);
        host.Provider.Answers("not json").Answers("still not json");

        await host.RunAsync(Guid.CreateVersion7(), TestTaskHandler.TaskKind, Cook);

        var failed = Assert.Single(await host.Host.OutboxAsync());
        Assert.Equal("Ai.AiTaskFailed.v1", failed.EventType);

        using var body = JsonDocument.Parse(failed.Body);
        Assert.Equal(AiOutputReason.MalformedJson, body.RootElement.GetProperty("reason").GetString());

        // A stable code and the AI service's own judgement about retrying, so an asking service does not keep a table
        // of which codes mean "try again".
        Assert.True(body.RootElement.GetProperty("isRetryable").GetBoolean());
    }

    [Fact]
    public async Task A_redelivered_command_does_not_pay_a_provider_twice()
    {
        await using var host = await AiHost.CreateAsync(withCapability: true);
        host.Provider.Answers(Document("Fine."));

        var taskId = Guid.CreateVersion7();
        var messageId = Guid.NewGuid();

        await host.Host.DeliverAsync(
            new Contracts.RunAiTaskV1(taskId, TestTaskHandler.TaskKind, Cook.ToString(), null, host.Host.Clock.UtcNow),
            envelope => { envelope.MessageId = messageId; envelope.Producer = "community"; });

        var again = await host.Host.DeliverAsync(
            new Contracts.RunAiTaskV1(taskId, TestTaskHandler.TaskKind, Cook.ToString(), null, host.Host.Clock.UtcNow),
            envelope => { envelope.MessageId = messageId; envelope.Producer = "community"; });

        Assert.Equal(DeliveryKind.Completed, again.Kind);

        // The inbox catches the duplicate before the handler. One call, one hold, one event.
        Assert.Single(host.Provider.Calls);
        Assert.Single(await HoldsAsync(host));
        Assert.Single(await host.Host.OutboxAsync());
    }

    [Fact]
    public async Task A_retry_under_the_same_task_id_answers_from_the_task_rather_than_running_again()
    {
        await using var host = await AiHost.CreateAsync(withCapability: true);
        host.Provider.Answers(Document("Fine."));

        var taskId = Guid.CreateVersion7();
        await host.RunAsync(taskId, TestTaskHandler.TaskKind, Cook);

        // A different message, the same task: the asking service retried. The id is the asker's, and naming it twice
        // does not buy a second provider call.
        Assert.Equal(DeliveryKind.Completed, (await host.RunAsync(taskId, TestTaskHandler.TaskKind, Cook)).Kind);

        Assert.Single(host.Provider.Calls);
        Assert.Single(await HoldsAsync(host));
    }

    [Fact]
    public async Task The_handler_is_given_the_account_the_pipeline_resolved_not_the_messages_word_for_it()
    {
        await using var host = await AiHost.CreateAsync(withCapability: true);
        host.Provider.Answers(Document("Fine."));

        await host.RunAsync(Guid.CreateVersion7(), TestTaskHandler.TaskKind, Cook, subjectId: Guid.Empty);

        var context = Assert.Single(host.Capability!.Handled);
        Assert.Equal(Domain.Managers.Envelope.PromptOwnerKey.Account(Cook), context.Owner);
        Assert.Equal(TestTemplates.GuardrailCheck, context.Template.Id);
    }

    [Fact]
    public async Task An_answer_that_drops_a_source_safety_caution_is_refused()
    {
        await using var host = await AiHost.CreateAsync(withCapability: true);

        host.Capability!.SourceWarnings.Add(
            new AiSafetyWarning(AiWarningKind.SafetyCaution, "The stock is made with shellfish; check the carton."));

        // Both answers leave the caution out, so the correction is spent and the run fails rather than showing a cook
        // less caution than the recipe it came from (AI-09).
        host.Provider.Answers(Document("Use an oat spread.")).Answers(Document("Use an oat spread."));

        var taskId = Guid.CreateVersion7();
        await host.RunAsync(taskId, TestTaskHandler.TaskKind, Cook);

        var task = await TaskAsync(host, taskId);
        Assert.Equal(AiTaskStatus.Failed, task.Status);
        Assert.Equal(AiOutputReason.SafetyWarningDropped, task.FailureReason);
    }

    [Fact]
    public async Task An_answer_that_keeps_the_source_safety_caution_is_accepted()
    {
        await using var host = await AiHost.CreateAsync(withCapability: true);

        const string Caution = "The stock is made with shellfish; check the carton.";
        host.Capability!.SourceWarnings.Add(new AiSafetyWarning(AiWarningKind.SafetyCaution, Caution));
        host.Provider.Answers(Document("Use an oat spread.", (AiWarningKind.SafetyCaution, Caution)));

        var taskId = Guid.CreateVersion7();
        await host.RunAsync(taskId, TestTaskHandler.TaskKind, Cook);

        Assert.Equal(AiTaskStatus.Completed, (await TaskAsync(host, taskId)).Status);
    }

    [Fact]
    public async Task A_kind_declared_with_no_handler_refuses_rather_than_reaching_a_provider()
    {
        await using var host = await AiHost.CreateAsync(declaredWithoutHandler: true);

        var taskId = Guid.CreateVersion7();
        await host.RunAsync(taskId, TestTaskHandler.TaskKind, Cook);

        Assert.Equal(Domain.Managers.AiErrorCodes.TaskKindUnknown, (await TaskAsync(host, taskId)).FailureReason);
        Assert.Empty(host.Provider.Calls);
    }

    [Fact]
    public async Task A_message_naming_no_task_or_no_account_is_dead_lettered()
    {
        await using var host = await AiHost.CreateAsync(withCapability: true);

        var noTask = await host.Host.DeliverAsync(new Contracts.RunAiTaskV1(
            Guid.Empty, TestTaskHandler.TaskKind, Cook.ToString(), null, host.Host.Clock.UtcNow));

        var noAccount = await host.Host.DeliverAsync(new Contracts.RunAiTaskV1(
            Guid.CreateVersion7(), TestTaskHandler.TaskKind, "not-an-account", null, host.Host.Clock.UtcNow));

        // A producer defect no retry will cure.
        Assert.Equal(DeliveryKind.DeadLettered, noTask.Kind);
        Assert.Equal(DeliveryKind.DeadLettered, noAccount.Kind);
    }

    [Fact]
    public async Task The_catalogue_refuses_one_kind_declared_twice()
    {
        var catalog = new AiTaskCatalog().Add(TestTaskHandler.Descriptor);

        Assert.Contains(
            "declared twice",
            Assert.Throws<InvalidOperationException>(() => catalog.Add(TestTaskHandler.Descriptor)).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void The_shipped_catalogue_offers_what_the_platform_declares_and_nothing_else()
    {
        // The allow-list is still an allow-list: an empty catalogue offers nothing, so a kind an asking service names
        // on a deployment that registered no capability is refused before anything is spent.
        Assert.False(new AiTaskCatalog().Offers(Contracts.AiTaskKinds.ModerationScore));
        Assert.False(new AiTaskCatalog().Offers("recipe.adaptation"));

        // And what this build offers is exactly the published vocabulary: moderation pre-scoring (AI-07, RP.3.4) and
        // the three pieces of submission assist (AI-04, RP.3.6), and nothing the later prompts have not brought yet.
        var catalog = new AiTaskCatalog();
        AiDomain.Capabilities(catalog);

        Assert.Equal(
            [.. Contracts.AiTaskKinds.All.Order(StringComparer.Ordinal)],
            [.. catalog.All.Select(descriptor => descriptor.Kind).Order(StringComparer.Ordinal)]);

        Assert.True(catalog.Offers(Contracts.AiTaskKinds.ModerationScore));
        Assert.True(catalog.Offers(Contracts.AiTaskKinds.RecipeTags));
        Assert.True(catalog.Offers(Contracts.AiTaskKinds.RecipeLineParse));
        Assert.True(catalog.Offers(Contracts.AiTaskKinds.RecipeNutrition));
        Assert.False(catalog.Offers("recipe.adaptation"));
    }

    private static string Document(string answer, params (AiWarningKind Kind, string Text)[] warnings) =>
        JsonSerializer.Serialize(new
        {
            schemaVersion = TestTaskHandler.SchemaVersion,
            answer,
            warnings = warnings.Select(warning => new
            {
                kind = warning.Kind.ToString().ToLowerInvariant(),
                text = warning.Text,
            }),
        });

    private static Task<AiTaskRow> TaskAsync(AiHost host, Guid taskId) =>
        host.ForAccountAsync(Cook, async context =>
        {
            var task = await context.Tasks.AsNoTracking().SingleAsync(row => row.Id == taskId);
            return new AiTaskRow(
                task.Status, task.FailureReason, task.ModelName, task.PromptTemplateId, task.PromptBodyChecksum,
                task.WasCorrected);
        });

    private static Task<List<AiHoldRow>> HoldsAsync(AiHost host) =>
        host.ForAccountAsync(Cook, async context => await context.Holds.AsNoTracking()
            .Select(hold => new AiHoldRow(hold.Status, hold.Estimate, hold.Settled))
            .ToListAsync());

    private static Task<List<AiPeriodRow>> PeriodsAsync(AiHost host) =>
        host.ForAccountAsync(Cook, async context => await context.AllowancePeriods.AsNoTracking()
            .Select(period => new AiPeriodRow(period.Allowance, period.Held, period.Spent, period.Allowance - period.Spent - period.Held))
            .ToListAsync());

    private static Task<List<AiCallRow>> CallsAsync(AiHost host) =>
        host.ForAccountAsync(Cook, async context => await context.CallRecords.AsNoTracking()
            .OrderBy(call => call.AttemptNumber)
            .Select(call => new AiCallRow(call.AttemptNumber, call.WasSchemaCorrection, call.Charged, call.ChargedFromEstimate))
            .ToListAsync());

    private sealed record AiTaskRow(
        AiTaskStatus Status,
        string? FailureReason,
        string? ModelName,
        string? PromptTemplateId,
        string? PromptBodyChecksum,
        bool WasCorrected);

    private sealed record AiHoldRow(AiHoldStatus Status, decimal Estimate, decimal? Settled);

    private sealed record AiPeriodRow(decimal Allowance, decimal Held, decimal Spent, decimal Remaining);

    private sealed record AiCallRow(int AttemptNumber, bool WasSchemaCorrection, decimal Charged, bool ChargedFromEstimate);
}

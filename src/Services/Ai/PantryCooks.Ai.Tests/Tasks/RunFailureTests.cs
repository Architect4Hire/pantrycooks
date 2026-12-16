using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.Ai.Domain.Managers.Prompts;
using PantryCooks.Ai.Domain.Managers.Tasks;
using PantryCooks.Ai.Tests.Support;
using PantryCooks.BuildingBlocks.Testing;

namespace PantryCooks.Ai.Tests.Tasks;

/// <summary>
/// What happens to a run that goes wrong in a way the capability did not report (both reviews).
/// </summary>
/// <remarks>
/// The invariant under test is that <b>no path leaves a task Running with nobody told</b>. An asking service shows a
/// cook a pending state until it hears back, so a task stuck in <c>Running</c> is a cook waiting for ever.
/// </remarks>
public class RunFailureTests
{
    private static readonly Guid Cook = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    [Fact]
    public async Task A_capability_that_throws_fails_the_task_and_tells_the_asking_service()
    {
        await using var host = await AiHost.CreateAsync(withCapability: true);

        // The capability's own code throwing, which is the case both reviews found. A provider failure is not the
        // same thing: the gateway classifies that one and the handler reports it, so the pipeline never sees an
        // exception at all.
        host.Capability!.Before = () => throw new InvalidOperationException("the capability's own bug");

        var taskId = Guid.CreateVersion7();
        var delivered = await host.RunAsync(taskId, TestTaskHandler.TaskKind, Cook);

        // Completed, not abandoned: without the catch the exception left the run, rolled the transaction back and was
        // redelivered until it dead-lettered, with the cook still waiting.
        Assert.Equal(DeliveryKind.Completed, delivered.Kind);

        var task = await TaskAsync(host, taskId);
        Assert.Equal(AiTaskStatus.Failed, task.Status);
        Assert.Equal("ai.task.handler_failed", task.FailureReason);

        var failed = Assert.Single(await host.Host.OutboxAsync());
        Assert.Equal("Ai.AiTaskFailed.v1", failed.EventType);
    }

    [Fact]
    public async Task A_provider_failure_the_gateway_classified_fails_the_task_too()
    {
        await using var host = await AiHost.CreateAsync(withCapability: true);

        // The ordinary path, beside the one above: the provider failed, the gateway classified it, the handler
        // reported it. The task still ends terminal and the asking service is still told.
        host.Provider.Throws(new HttpRequestException("down", null, System.Net.HttpStatusCode.ServiceUnavailable));

        var taskId = Guid.CreateVersion7();
        Assert.Equal(DeliveryKind.Completed, (await host.RunAsync(taskId, TestTaskHandler.TaskKind, Cook)).Kind);

        Assert.Equal(AiTaskStatus.Failed, (await TaskAsync(host, taskId)).Status);
        Assert.Equal("Ai.AiTaskFailed.v1", Assert.Single(await host.Host.OutboxAsync()).EventType);
    }

    [Fact]
    public async Task A_host_with_no_model_configured_fails_the_task_rather_than_dead_lettering_it()
    {
        await using var host = await AiHost.CreateAsync(withCapability: true);

        // Exactly what a development host with Models:AzureOpenAi off registers.
        host.Provider.Throws(new Domain.Gateways.AiProviderNotConfiguredException("chat"));

        var taskId = Guid.CreateVersion7();
        Assert.Equal(DeliveryKind.Completed, (await host.RunAsync(taskId, TestTaskHandler.TaskKind, Cook)).Kind);

        var task = await TaskAsync(host, taskId);
        Assert.Equal(AiTaskStatus.Failed, task.Status);
        Assert.Equal("ai.provider.not_configured", task.FailureReason);

        // Not retryable: the host started deliberately without a deployment, so asking again changes nothing.
        using var body = JsonDocument.Parse(Assert.Single(await host.Host.OutboxAsync()).Body);
        Assert.False(body.RootElement.GetProperty("isRetryable").GetBoolean());
    }

    [Fact]
    public async Task No_failure_path_leaves_a_task_running()
    {
        // The invariant itself, over every refusal the pipeline can reach without a capability registered.
        await using var host = await AiHost.CreateAsync();

        var taskId = Guid.CreateVersion7();
        await host.RunAsync(taskId, "moderation.score", Cook);

        var task = await TaskAsync(host, taskId);
        Assert.NotEqual(AiTaskStatus.Running, task.Status);
        Assert.NotEqual(AiTaskStatus.Requested, task.Status);
    }

    [Fact]
    public async Task A_failed_run_releases_its_lease_so_nothing_is_left_claimed()
    {
        await using var host = await AiHost.CreateAsync(withCapability: true);

        var taskId = Guid.CreateVersion7();
        await host.RunAsync(taskId, TestTaskHandler.TaskKind, Cook);

        var task = await TaskAsync(host, taskId);

        // A terminal task holds no lease. A lease left behind would make the task look claimed to the sweep and to
        // any later delivery, which is the shape of the orphaned-task failure both reviews looked for.
        Assert.Null(task.LeaseToken);
        Assert.Null(task.LeaseExpiresAt);
    }

    [Fact]
    public async Task The_capability_check_refuses_a_kind_with_no_handler_a_missing_template_and_a_mismatched_class()
    {
        await using var host = await AiHost.CreateAsync(declaredWithoutHandler: true);

        var templates = host.Host.Services.GetRequiredService<IPromptTemplateStore>();

        // Declared with no handler: the deployment would accept work nothing could do.
        var noHandler = AiCapabilityCheck.Problems(
            new AiTaskCatalog().Add(TestTaskHandler.Descriptor), [], templates);

        Assert.Contains("no IAiTaskHandler registered", Assert.Single(noHandler), StringComparison.Ordinal);

        // Naming a template nobody loaded.
        var noTemplate = AiCapabilityCheck.Problems(
            new AiTaskCatalog().Add(TestTaskHandler.Descriptor with { PromptTemplateId = "test.never-written" }),
            [host.Capability ?? new TestTaskHandler(host.Host.Services.GetRequiredService<IServiceScopeFactory>())],
            templates);

        Assert.Contains("is not loaded", Assert.Single(noTemplate), StringComparison.Ordinal);

        // Claiming a gentler caution than its own template declares.
        var mismatched = AiCapabilityCheck.Problems(
            new AiTaskCatalog().Add(TestTaskHandler.Descriptor with { SafetyClass = PromptSafetyClass.None }),
            [host.Capability ?? new TestTaskHandler(host.Host.Services.GetRequiredService<IServiceScopeFactory>())],
            templates);

        Assert.Contains("how carefully it is instructed", Assert.Single(mismatched), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_capability_check_passes_a_capability_whose_pieces_agree()
    {
        await using var host = await AiHost.CreateAsync(withCapability: true);

        Assert.Empty(AiCapabilityCheck.Problems(
            host.Host.Services.GetRequiredService<AiTaskCatalog>(),
            host.Host.Services.GetServices<IAiTaskHandler>(),
            host.Host.Services.GetRequiredService<IPromptTemplateStore>()));
    }

    private static Task<AiTaskRow> TaskAsync(AiHost host, Guid taskId) =>
        host.ForAccountAsync(Cook, async context =>
        {
            var task = await context.Tasks.AsNoTracking().SingleAsync(row => row.Id == taskId);
            return new AiTaskRow(task.Status, task.FailureReason, task.LeaseToken, task.LeaseExpiresAt);
        });

    private sealed record AiTaskRow(
        AiTaskStatus Status, string? FailureReason, Guid? LeaseToken, DateTimeOffset? LeaseExpiresAt);
}

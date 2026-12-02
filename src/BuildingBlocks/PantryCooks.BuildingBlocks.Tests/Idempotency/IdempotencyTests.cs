using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Idempotency;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.BuildingBlocks.Tests.Fixtures;

namespace PantryCooks.BuildingBlocks.Tests.Idempotency;

/// <summary>
/// A retryable command runs at most once per key (<c>.claude/rules/api-contract.md</c>): a replay answers with the
/// stored result, the key is scoped to its account, and a failure is never remembered.
/// </summary>
public class IdempotencyTests
{
    private static Task<IdempotentOutcome<string>> MakeAsync(
        ServiceTestHost<WidgetsDbContext> host, string account, string? key, string name, bool keyRequired = true, bool fail = false) =>
        host.InScopeAsync(provider =>
        {
            var executor = provider.GetRequiredService<IIdempotentCommandExecutor>();
            var context = provider.GetRequiredService<WidgetsDbContext>();

            return executor.ExecuteAsync<string>(
                new IdempotentCommand(account, HouseholdId: null, "widgets.make", key, new { name }, keyRequired),
                async cancellationToken =>
                {
                    context.Widgets.Add(new Widget { Id = Guid.NewGuid(), Name = name + Guid.NewGuid() });
                    await context.SaveChangesAsync(cancellationToken);
                    return fail
                        ? OperationError.Of("widgets.widget.unprocessable", "No.")
                        : OperationResult<string>.Success($"made {name}");
                },
                CancellationToken.None);
        });

    private static Task<int> WidgetCountAsync(ServiceTestHost<WidgetsDbContext> host) =>
        host.QueryAsync(context => context.Widgets.CountAsync());

    [Fact]
    public async Task The_same_request_with_the_same_key_runs_once_and_replays_its_result()
    {
        await using var host = await WidgetsHost.CreateAsync();

        var first = await MakeAsync(host, "account-a", "key-1", "cog");
        var second = await MakeAsync(host, "account-a", "key-1", "cog");

        Assert.False(first.Replayed);
        Assert.True(second.Replayed);
        Assert.Equal("made cog", second.Result.Value);
        Assert.Equal(1, await WidgetCountAsync(host));
    }

    [Fact]
    public async Task A_key_reused_for_a_different_request_is_refused()
    {
        await using var host = await WidgetsHost.CreateAsync();

        await MakeAsync(host, "account-a", "key-1", "cog");
        var reused = await MakeAsync(host, "account-a", "key-1", "spring");

        Assert.Equal(IdempotencyPolicy.KeyReusedCode, reused.Result.Error!.Code);
        Assert.Equal(1, await WidgetCountAsync(host));
    }

    [Fact]
    public async Task A_key_belongs_to_one_account()
    {
        await using var host = await WidgetsHost.CreateAsync();

        await MakeAsync(host, "account-a", "shared-key", "cog");
        var other = await MakeAsync(host, "account-b", "shared-key", "cog");

        // Account B's request runs: it never sees, or replays, account A's result.
        Assert.False(other.Replayed);
        Assert.Equal(2, await WidgetCountAsync(host));
    }

    [Fact]
    public async Task A_failure_is_not_remembered_and_its_writes_roll_back()
    {
        await using var host = await WidgetsHost.CreateAsync();

        var failed = await MakeAsync(host, "account-a", "key-1", "cog", fail: true);
        Assert.False(failed.Result.Succeeded);
        Assert.Equal(0, await WidgetCountAsync(host));

        var retried = await MakeAsync(host, "account-a", "key-1", "cog");
        Assert.True(retried.Result.Succeeded);
        Assert.False(retried.Replayed);
        Assert.Equal(1, await WidgetCountAsync(host));
    }

    [Fact]
    public async Task A_missing_or_unprintable_key_is_refused_when_one_is_required()
    {
        await using var host = await WidgetsHost.CreateAsync();

        var missing = await MakeAsync(host, "account-a", key: null, "cog");
        var invalid = await MakeAsync(host, "account-a", key: "has space", "cog");
        var optional = await MakeAsync(host, "account-a", key: null, "cog", keyRequired: false);

        Assert.Equal(IdempotencyPolicy.KeyRequiredCode, missing.Result.Error!.Code);
        Assert.Equal(IdempotencyPolicy.KeyInvalidCode, invalid.Result.Error!.Code);
        Assert.True(optional.Result.Succeeded);
    }

    [Fact]
    public async Task A_key_past_its_retention_runs_afresh()
    {
        await using var host = await WidgetsHost.CreateAsync();

        await MakeAsync(host, "account-a", "key-1", "cog");
        host.Clock.Advance(IdempotencyPolicy.Retention + TimeSpan.FromMinutes(1));
        var later = await MakeAsync(host, "account-a", "key-1", "cog");

        Assert.False(later.Replayed);
        Assert.Equal(2, await WidgetCountAsync(host));
    }

    [Fact]
    public async Task Erasing_an_account_removes_its_keys_and_leaves_everyone_elses()
    {
        await using var host = await WidgetsHost.CreateAsync();
        await MakeAsync(host, "account-a", "key-1", "cog");
        await MakeAsync(host, "account-b", "key-1", "cog");

        var erased = await host.InScopeAsync(provider => Persistence.TransportDataErasure.EraseAccountAsync(
            provider.GetRequiredService<WidgetsDbContext>(), "account-a", CancellationToken.None));

        Assert.Equal(1, erased);
        Assert.False((await MakeAsync(host, "account-a", "key-1", "cog")).Replayed);
        Assert.True((await MakeAsync(host, "account-b", "key-1", "cog")).Replayed);
    }
}

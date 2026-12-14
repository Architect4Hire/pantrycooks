using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.Ai.Domain.Managers;
using PantryCooks.Ai.Domain.Managers.Metering;
using PantryCooks.Ai.Tests.Support;
using PantryCooks.BuildingBlocks.Testing;

namespace PantryCooks.Ai.Tests.Metering;

/// <summary>
/// Two accounts, as <c>.claude/rules/tenancy.md</c> requires of every account feature: nothing of one account's
/// allowance, holds, tasks or call provenance reaches the other, through a read, a write, a run or the sweep.
/// </summary>
/// <remarks>
/// Everything in the <c>ai</c> schema is account-owned, so this is the isolation test for the whole service rather
/// than for one entity. A single-account test would not be coverage.
/// </remarks>
public class AllowanceIsolationTests
{
    private static readonly Guid AccountA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid AccountB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    [Fact]
    public async Task Each_account_reads_its_own_allowance_and_nothing_of_the_others()
    {
        await using var host = await AiHost.CreateAsync(withCapability: true);
        host.Provider.Answers(Document("Fine."));

        await host.RunAsync(Guid.CreateVersion7(), TestTaskHandler.TaskKind, AccountA);

        var a = await host.AllowanceAsync(AccountA);
        var b = await host.AllowanceAsync(AccountB);

        Assert.True(a.Succeeded);
        Assert.True(b.Succeeded);

        // A spent a call; B has spent nothing and is told nothing about A.
        Assert.Equal(10m, a.Value!.Spent);
        Assert.Equal(0m, b.Value!.Spent);
        Assert.Equal(1_000m, b.Value.Remaining);
    }

    [Fact]
    public async Task One_accounts_spending_never_refuses_the_other()
    {
        await using var host = await AiHost.CreateAsync(
            withCapability: true, settings: options => options.DefaultAllowance = 20m);

        host.Provider.Answers(Document("Fine."));

        // A's whole allowance is reserved and spent by one run.
        await host.RunAsync(Guid.CreateVersion7(), TestTaskHandler.TaskKind, AccountA);

        host.Provider.Answers(Document("Fine too."));
        var taskId = Guid.CreateVersion7();
        await host.RunAsync(taskId, TestTaskHandler.TaskKind, AccountB);

        var tasks = await host.ForAccountAsync(AccountB, async context =>
            await context.Tasks.AsNoTracking().Select(task => new { task.Id, task.Status }).ToListAsync());

        // B is admitted on its own period. An allowance is per account, which is what a shared counter would break.
        Assert.Equal(Domain.Managers.Tasks.AiTaskStatus.Completed, Assert.Single(tasks, task => task.Id == taskId).Status);
    }

    [Fact]
    public async Task A_read_with_no_session_finds_nothing()
    {
        await using var host = await AiHost.CreateAsync(withCapability: true);
        host.Provider.Answers(Document("Fine."));

        await host.RunAsync(Guid.CreateVersion7(), TestTaskHandler.TaskKind, AccountA);

        host.Caller.Anonymous();

        var rows = await host.Host.QueryAsync(async context => new
        {
            Tasks = await context.Tasks.CountAsync(),
            Holds = await context.Holds.CountAsync(),
            Periods = await context.AllowancePeriods.CountAsync(),
            Calls = await context.CallRecords.CountAsync(),
        });

        // No account, no rows: the query filter answers nothing rather than everything
        // (.claude/rules/tenancy.md, "Persistence").
        Assert.Equal(0, rows.Tasks);
        Assert.Equal(0, rows.Holds);
        Assert.Equal(0, rows.Periods);
        Assert.Equal(0, rows.Calls);
    }

    [Fact]
    public async Task A_row_cannot_be_written_for_an_account_other_than_the_one_being_acted_for()
    {
        await using var host = await AiHost.CreateAsync();

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            host.ForAccountAsync(AccountA, async context =>
            {
                context.Allowances.Add(new AiAllowance
                {
                    AccountId = AccountB,
                    UpdatedAt = host.Host.Clock.UtcNow,
                    Version = 1,
                });

                await context.SaveChangesAsync();
                return true;
            }));

        // The query filter guards reads; this guards writes. A layer that passed the wrong id fails loudly instead of
        // charging somebody else's allowance (IdentityDbContext's rule, PC-45).
        Assert.Contains("only for the account being acted for", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_signed_in_request_cannot_act_for_another_account()
    {
        await using var host = await AiHost.CreateAsync();

        host.Caller.SignedIn(AccountA);

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            host.Host.InScopeAsync(provider =>
            {
                using var acting = provider.GetRequiredService<IAiAccountContext>().ActFor(AccountB);
                return Task.FromResult(true);
            }));

        // The account comes from the session only (.claude/rules/tenancy.md, "Resolution"). A worker's token carries
        // none at all, which is the case the scope exists for.
        Assert.Contains("may not act for another account", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_scope_cannot_be_nested()
    {
        await using var host = await AiHost.CreateAsync();

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            host.Host.InScopeAsync(provider =>
            {
                var account = provider.GetRequiredService<IAiAccountContext>();
                using var outer = account.ActFor(AccountA);
                using var inner = account.ActFor(AccountB);
                return Task.FromResult(true);
            }));

        // Nesting would make "which account is this scope for?" depend on where in the call stack you ask, which is
        // exactly the ambiguity a query filter cannot survive.
        Assert.Contains("already acting for an account", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_accounts_deletion_takes_its_allowance_its_holds_its_tasks_and_its_provenance_and_leaves_the_other()
    {
        await using var host = await AiHost.CreateAsync(withCapability: true);

        host.Provider.Answers(Document("For A.")).Answers(Document("For B."));
        await host.RunAsync(Guid.CreateVersion7(), TestTaskHandler.TaskKind, AccountA);
        await host.RunAsync(Guid.CreateVersion7(), TestTaskHandler.TaskKind, AccountB);

        var delivered = await host.DeliverDeletionAsync(AccountA.ToString());
        Assert.Equal(DeliveryKind.Completed, delivered.Kind);

        var gone = await host.ForAccountAsync(AccountA, async context => new
        {
            Tasks = await context.Tasks.CountAsync(),
            Periods = await context.AllowancePeriods.CountAsync(),
            Calls = await context.CallRecords.CountAsync(),
        });

        var kept = await host.ForAccountAsync(AccountB, async context => new
        {
            Tasks = await context.Tasks.CountAsync(),
            Periods = await context.AllowancePeriods.CountAsync(),
            Calls = await context.CallRecords.CountAsync(),
        });

        // All of it goes: unlike a moderation decision or a published recipe, there is no row here worth keeping
        // without its person (AccountErasure.Delete).
        Assert.Equal(0, gone.Tasks);
        Assert.Equal(0, gone.Periods);
        Assert.Equal(0, gone.Calls);

        Assert.Equal(1, kept.Tasks);
        Assert.Equal(1, kept.Periods);
        Assert.Equal(1, kept.Calls);
    }

    [Fact]
    public async Task The_deletion_answers_in_the_erasures_own_transaction()
    {
        await using var host = await AiHost.CreateAsync();

        await host.DeliverDeletionAsync(AccountA.ToString());

        var answer = Assert.Single(await host.Host.OutboxAsync());

        // Identity is told only about an erasure that committed, and an account that never used AI still answers —
        // Identity is owed a reply from every participant, and "nothing to erase" is a complete answer.
        Assert.Equal("Ai.AccountDataErased.v1", answer.EventType);
        Assert.Equal(AccountA.ToString(), answer.AccountId);
    }

    [Fact]
    public async Task A_deletion_naming_something_that_is_not_an_account_is_dead_lettered()
    {
        await using var host = await AiHost.CreateAsync();

        Assert.Equal(DeliveryKind.DeadLettered, (await host.DeliverDeletionAsync("not-an-account")).Kind);
    }

    private static string Document(string answer) =>
        JsonSerializer.Serialize(new
        {
            schemaVersion = TestTaskHandler.SchemaVersion,
            answer,
            warnings = Array.Empty<object>(),
        });
}

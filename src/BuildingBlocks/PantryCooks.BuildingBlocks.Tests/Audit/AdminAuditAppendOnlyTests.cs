using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Audit;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.BuildingBlocks.Tests.Analytics;
using PantryCooks.BuildingBlocks.Tests.Fixtures;

namespace PantryCooks.BuildingBlocks.Tests.Audit;

/// <summary>
/// A recorded action cannot be changed or deleted (RP.3.1, AD-09) — and the refusal is the <b>database's</b>, not the
/// application's, so it holds for a stray repository, a migration or a hand-typed statement as much as for a facade.
/// </summary>
/// <remarks>
/// The tests run on SQLite, where the test host creates the same two refusals the migration creates on SQL Server
/// (<see cref="AdminAuditAppendOnly"/>); <c>EnsureCreated</c> runs no migration, so without that there would be no
/// trigger here and these tests would be proving the interceptor instead.
/// </remarks>
public class AdminAuditAppendOnlyTests
{
    private static Task<ServiceTestHost<WidgetsDbContext>> HostAsync() =>
        ServiceTestHost<WidgetsDbContext>.CreateAsync(
            "Recipes",
            services => services.Replace(ServiceDescriptor.Scoped<ICurrentCaller>(
                _ => FakeCaller.Staff(Actor, PlatformRoleNames.Editor))));

    private static readonly Guid Actor = Guid.CreateVersion7();

    private static Task RecordedAsync(ServiceTestHost<WidgetsDbContext> host, string slug = "winter-stew") =>
        host.InScopeAsync(async provider =>
        {
            provider.GetRequiredService<IAdminAuditLog>().Record(new AdminAuditEntryDraft(
                AdminAuditActions.RecipePublished, AdminAuditSubject.Of(Guid.CreateVersion7(), slug),
                From: "draft", To: "published"));

            await provider.GetRequiredService<WidgetsDbContext>().SaveChangesAsync();
        });

    [Fact]
    public async Task The_database_refuses_to_change_a_recorded_action()
    {
        await using var host = await HostAsync();
        await RecordedAsync(host);

        var refused = await Assert.ThrowsAsync<SqliteException>(() => host.ExecuteSqlAsync(
            """UPDATE "AdminAuditEntries" SET "Reason" = 'rewritten';"""));

        Assert.Contains("append-only", refused.Message, StringComparison.Ordinal);
        Assert.Null(Assert.Single(await host.AdminAuditAsync()).Reason);
    }

    [Fact]
    public async Task The_database_refuses_to_move_an_action_to_another_subject_or_another_actor()
    {
        await using var host = await HostAsync();
        await RecordedAsync(host);

        await Assert.ThrowsAsync<SqliteException>(() => host.ExecuteSqlAsync(
            """UPDATE "AdminAuditEntries" SET "SubjectKey" = 'someone-elses-recipe';"""));

        // Nor to blame a different account for it: the actor may only ever be cleared.
        await Assert.ThrowsAsync<SqliteException>(() => host.ExecuteSqlAsync(
            $"""UPDATE "AdminAuditEntries" SET "ActorAccountId" = '{Guid.CreateVersion7()}';"""));

        var row = Assert.Single(await host.AdminAuditAsync());
        Assert.Equal(("winter-stew", Actor), (row.SubjectKey, row.ActorAccountId));
    }

    [Fact]
    public async Task The_database_refuses_to_delete_a_recorded_action()
    {
        await using var host = await HostAsync();
        await RecordedAsync(host);

        var refused = await Assert.ThrowsAsync<SqliteException>(() => host.ExecuteSqlAsync(
            """DELETE FROM "AdminAuditEntries";"""));

        Assert.Contains("cannot be deleted", refused.Message, StringComparison.Ordinal);
        Assert.Single(await host.AdminAuditAsync());
    }

    [Fact]
    public async Task Clearing_the_actor_is_the_one_change_the_log_allows()
    {
        await using var host = await HostAsync();
        await RecordedAsync(host);

        var anonymised = await host.InScopeAsync(provider => AdminAuditDataErasure.EraseAccountAsync(
            provider.GetRequiredService<ServiceDbContext>(), Actor, CancellationToken.None));

        Assert.Equal(1, anonymised);

        // The action stays and says what was done; it no longer says by whom.
        var row = Assert.Single(await host.AdminAuditAsync());
        Assert.Null(row.ActorAccountId);
        Assert.Equal(
            (AdminAuditActions.RecipePublished, "winter-stew", PlatformRoleNames.Editor, "published"),
            (row.Action, row.SubjectKey, row.ActorRole, row.ToState));
    }

    [Fact]
    public async Task An_account_that_recorded_nothing_is_erased_without_an_error()
    {
        // Most deleted accounts never took an admin action. The erasure runs for every one of them, so a statement
        // that matches no row must do nothing rather than look like a delete to the trigger.
        await using var host = await HostAsync();
        await RecordedAsync(host);

        var anonymised = await host.InScopeAsync(provider => AdminAuditDataErasure.EraseAccountAsync(
            provider.GetRequiredService<ServiceDbContext>(), Guid.CreateVersion7(), CancellationToken.None));

        Assert.Equal(0, anonymised);
        Assert.Equal(Actor, Assert.Single(await host.AdminAuditAsync()).ActorAccountId);
    }

    [Fact]
    public async Task Code_that_tries_to_change_a_recorded_action_is_told_what_it_tried_to_change()
    {
        // The database is what guarantees the log; this is so a developer sees the property rather than a trigger's
        // SQL error.
        await using var host = await HostAsync();
        await RecordedAsync(host);

        var refused = await Assert.ThrowsAsync<AdminAuditAppendOnlyException>(() => host.InScopeAsync(async provider =>
        {
            var context = provider.GetRequiredService<ServiceDbContext>();
            var row = await context.AdminAuditEntries.SingleAsync();
            row.Reason = "rewritten";
            await context.SaveChangesAsync();
        }));

        Assert.Contains(nameof(AdminAuditEntryRow.Reason), refused.Message, StringComparison.Ordinal);
        Assert.Null(Assert.Single(await host.AdminAuditAsync()).Reason);
    }

    [Fact]
    public async Task Code_that_tries_to_delete_a_recorded_action_is_refused_before_a_statement_is_sent()
    {
        await using var host = await HostAsync();
        await RecordedAsync(host);

        await Assert.ThrowsAsync<AdminAuditAppendOnlyException>(() => host.InScopeAsync(async provider =>
        {
            var context = provider.GetRequiredService<ServiceDbContext>();
            context.AdminAuditEntries.Remove(await context.AdminAuditEntries.SingleAsync());
            await context.SaveChangesAsync();
        }));

        Assert.Single(await host.AdminAuditAsync());
    }

    [Fact]
    public async Task Code_may_clear_the_actor_through_the_tracker_too_and_nothing_else_with_it()
    {
        await using var host = await HostAsync();
        await RecordedAsync(host);

        await host.InScopeAsync(async provider =>
        {
            var context = provider.GetRequiredService<ServiceDbContext>();
            var row = await context.AdminAuditEntries.SingleAsync();
            row.ActorAccountId = null;
            await context.SaveChangesAsync();
        });

        Assert.Null(Assert.Single(await host.AdminAuditAsync()).ActorAccountId);

        // The same save with anything else in it is still refused.
        await RecordedAsync(host, "another-stew");
        await Assert.ThrowsAsync<AdminAuditAppendOnlyException>(() => host.InScopeAsync(async provider =>
        {
            var context = provider.GetRequiredService<ServiceDbContext>();
            var row = await context.AdminAuditEntries.SingleAsync(entry => entry.ActorAccountId != null);
            row.ActorAccountId = null;
            row.ToState = "hidden";
            await context.SaveChangesAsync();
        }));
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Persistence.Audit;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.BuildingBlocks.Tests.Analytics;
using PantryCooks.BuildingBlocks.Tests.Fixtures;

namespace PantryCooks.BuildingBlocks.Tests.Audit;

/// <summary>
/// What the admin audit log writes down and what it refuses (RP.3.1, AD-09): the catalogue is the whole vocabulary,
/// the actor comes from the token, and the row commits with the change it describes or not at all.
/// </summary>
/// <remarks>
/// The host is the tests' own <c>Widgets</c> schema under the name of a service the catalogue knows, so the
/// catalogue stays the shipped list with no test-only action in it.
/// </remarks>
public class AdminAuditRecordingTests
{
    private static readonly Guid Moderator = Guid.CreateVersion7();

    private static Task<ServiceTestHost<WidgetsDbContext>> HostAsync(ICurrentCaller caller) =>
        ServiceTestHost<WidgetsDbContext>.CreateAsync(
            "Recipes",
            services => services.Replace(ServiceDescriptor.Scoped(_ => caller)));

    private static FakeCaller Editor() => FakeCaller.Staff(Guid.CreateVersion7(), PlatformRoleNames.Editor);

    private static Task RecordAsync(
        ServiceTestHost<WidgetsDbContext> host, AdminAuditEntryDraft entry, bool save = true) =>
        host.InScopeAsync(async provider =>
        {
            provider.GetRequiredService<IAdminAuditLog>().Record(entry);
            if (save)
            {
                await provider.GetRequiredService<WidgetsDbContext>().SaveChangesAsync();
            }
        });

    private static AdminAuditEntryDraft Published(Guid recipeId, string slug = "winter-stew") =>
        new(AdminAuditActions.RecipePublished, AdminAuditSubject.Of(recipeId, slug), From: "draft", To: "published");

    [Fact]
    public async Task A_declared_action_is_recorded_with_who_acted_what_it_was_about_and_when()
    {
        var caller = Editor();
        await using var host = await HostAsync(caller);
        var recipeId = Guid.CreateVersion7();

        await RecordAsync(host, Published(recipeId));

        var row = Assert.Single(await host.AdminAuditAsync());
        Assert.Equal(
            (AdminAuditActions.RecipePublished, "recipes", "recipe", recipeId, "winter-stew"),
            (row.Action, row.Service, row.Subject, row.SubjectId, row.SubjectKey));
        Assert.Equal(
            (Guid.Parse(caller.AccountId!), PlatformRoleNames.Editor, "draft", "published"),
            (row.ActorAccountId, row.ActorRole, row.FromState, row.ToState));
        Assert.Equal(host.Clock.UtcNow, row.At);

        // The request it was part of, so one admin's sequence of actions can be read together.
        Assert.NotEmpty(row.CorrelationId);
    }

    [Fact]
    public async Task A_recorded_action_the_caller_takes_back_is_never_written()
    {
        var caller = Editor();
        await using var host = await HostAsync(caller);

        // What a DataLayer does when the write it recorded is refused inside a transaction it did not open — a
        // consumer host's, which commits the handler's inbox row in the same save (RP.3.2, PC-266). It cannot roll
        // that transaction back or clear the tracker, both of which belong to whoever opened it, so it takes back
        // only its own row. Without this, a change that never happened would be recorded as if it had.
        await host.InScopeAsync(async provider =>
        {
            var audit = provider.GetRequiredService<IAdminAuditLog>();
            audit.Record(Published(Guid.CreateVersion7()));
            audit.Forget();

            // Whatever else the transaction goes on to save, the row that was taken back is not among it.
            await provider.GetRequiredService<WidgetsDbContext>().SaveChangesAsync();
        });

        Assert.Empty(await host.AdminAuditAsync());
    }

    [Fact]
    public async Task Taking_one_action_back_leaves_what_was_recorded_beside_it()
    {
        var caller = Editor();
        await using var host = await HostAsync(caller);
        var kept = Guid.CreateVersion7();

        // Forget is for the refusal that has just happened, and the rows already committed are not its to touch: a
        // committed row can never be changed or deleted at all (AdminAuditAppendOnly).
        await RecordAsync(host, Published(kept, "kept-stew"));

        await host.InScopeAsync(async provider =>
        {
            var audit = provider.GetRequiredService<IAdminAuditLog>();
            audit.Record(Published(Guid.CreateVersion7(), "refused-stew"));
            audit.Forget();
            await provider.GetRequiredService<WidgetsDbContext>().SaveChangesAsync();
        });

        var row = Assert.Single(await host.AdminAuditAsync());
        Assert.Equal("kept-stew", row.SubjectKey);
    }

    [Fact]
    public async Task An_action_the_catalogue_does_not_declare_is_refused_and_nothing_is_written()
    {
        await using var host = await HostAsync(Editor());

        var refused = await Assert.ThrowsAsync<AdminAuditContractException>(() => RecordAsync(
            host, new AdminAuditEntryDraft("recipes.recipe.deleted", AdminAuditSubject.Of(Guid.CreateVersion7()))));

        Assert.Contains("not a declared admin action", refused.Message, StringComparison.Ordinal);
        Assert.Empty(await host.AdminAuditAsync());
    }

    [Fact]
    public async Task An_action_that_belongs_to_another_service_is_refused()
    {
        await using var host = await HostAsync(Editor());

        var refused = await Assert.ThrowsAsync<AdminAuditContractException>(() => RecordAsync(
            host, new AdminAuditEntryDraft(AdminAuditActions.IngredientCreated, AdminAuditSubject.Keyed("red-onion"))));

        Assert.Contains("belongs to catalog", refused.Message, StringComparison.Ordinal);
        Assert.Empty(await host.AdminAuditAsync());
    }

    [Fact]
    public async Task An_action_that_names_nothing_it_was_done_to_is_refused()
    {
        await using var host = await HostAsync(Editor());

        await Assert.ThrowsAsync<AdminAuditContractException>(() => RecordAsync(
            host, new AdminAuditEntryDraft(AdminAuditActions.RecipePublished, new AdminAuditSubject(null, "   "))));

        Assert.Empty(await host.AdminAuditAsync());
    }

    [Fact]
    public async Task An_action_that_requires_a_reason_is_refused_without_one()
    {
        var moderator = FakeCaller.Staff(Moderator, PlatformRoleNames.Moderator);
        await using var host = await HostAsync(moderator);

        var refused = await Assert.ThrowsAsync<AdminAuditContractException>(() => RecordAsync(
            host, new AdminAuditEntryDraft(AdminAuditActions.RecipeTagOverrideSet, AdminAuditSubject.Of(Guid.CreateVersion7(), "milk"))));

        Assert.Contains("requires a reason", refused.Message, StringComparison.Ordinal);

        // Whitespace is not a reason either.
        await Assert.ThrowsAsync<AdminAuditContractException>(() => RecordAsync(
            host,
            new AdminAuditEntryDraft(
                AdminAuditActions.RecipeTagOverrideCleared, AdminAuditSubject.Of(Guid.CreateVersion7(), "milk"), "  ")));

        Assert.Empty(await host.AdminAuditAsync());
    }

    [Fact]
    public async Task A_word_longer_than_the_column_that_holds_it_is_refused_rather_than_truncated()
    {
        var moderator = FakeCaller.Staff(Moderator, PlatformRoleNames.Moderator);
        await using var host = await HostAsync(moderator);

        var refused = await Assert.ThrowsAsync<AdminAuditContractException>(() => RecordAsync(
            host,
            new AdminAuditEntryDraft(
                AdminAuditActions.RecipeTagOverrideSet,
                AdminAuditSubject.Of(Guid.CreateVersion7(), "milk"),
                new string('a', AdminAuditPolicy.ReasonMaxLength + 1))));

        Assert.Contains("the log holds", refused.Message, StringComparison.Ordinal);
        Assert.Empty(await host.AdminAuditAsync());
    }

    [Theory]
    [InlineData]
    [InlineData(PlatformRoleNames.Moderator)]
    [InlineData(PlatformRoleNames.TestKitchen, PlatformRoleNames.PlatformAdmin)]
    public async Task A_user_holding_none_of_the_actions_roles_is_refused(params string[] roles)
    {
        // The route's own [Authorize] should have refused the request first, so a row that said otherwise would be
        // writing a mis-wired route down as fact.
        await using var host = await HostAsync(FakeCaller.Staff(Guid.CreateVersion7(), roles));

        var refused = await Assert.ThrowsAsync<AdminAuditContractException>(
            () => RecordAsync(host, Published(Guid.CreateVersion7())));

        Assert.Contains("is Editor's", refused.Message, StringComparison.Ordinal);
        Assert.Empty(await host.AdminAuditAsync());
    }

    [Fact]
    public async Task An_action_with_no_session_behind_it_is_recorded_as_the_service_and_never_refused()
    {
        // A background job of the service's own — a development library seeding itself (RP.1.17). The change is
        // happening either way, and a log that threw here would stop it.
        await using var host = await HostAsync(FakeCaller.Anonymous());

        await RecordAsync(host, Published(Guid.CreateVersion7()));

        var row = Assert.Single(await host.AdminAuditAsync());
        Assert.Null(row.ActorAccountId);
        Assert.Equal("service:recipes", row.ActorRole);
    }

    [Fact]
    public async Task A_service_acting_for_itself_is_recorded_under_its_own_name()
    {
        await using var host = await HostAsync(FakeCaller.Service("search"));

        await RecordAsync(host, Published(Guid.CreateVersion7()));

        Assert.Equal("service:search", Assert.Single(await host.AdminAuditAsync()).ActorRole);
    }

    [Fact]
    public async Task The_row_is_written_by_the_save_that_writes_the_change_and_by_nothing_else()
    {
        await using var host = await HostAsync(Editor());

        // Recorded and never saved: the action did not happen, so neither did the record of it.
        await RecordAsync(host, Published(Guid.CreateVersion7()), save: false);
        Assert.Empty(await host.AdminAuditAsync());

        // Recorded beside a change, in one save: both or neither.
        await host.InScopeAsync(async provider =>
        {
            provider.GetRequiredService<IAdminAuditLog>().Record(Published(Guid.CreateVersion7()));
            var context = provider.GetRequiredService<WidgetsDbContext>();
            context.Widgets.Add(new Widget { Id = Guid.CreateVersion7(), Name = "published" });
            await context.SaveChangesAsync();
        });

        Assert.Single(await host.AdminAuditAsync());
        Assert.Equal(1, await host.QueryAsync(context => context.Widgets.CountAsync()));
    }

    [Fact]
    public async Task A_transaction_that_rolls_back_takes_the_record_with_it()
    {
        await using var host = await HostAsync(Editor());

        await host.InScopeAsync(async provider =>
        {
            var context = provider.GetRequiredService<WidgetsDbContext>();
            await using var transaction = await context.Database.BeginTransactionAsync();

            provider.GetRequiredService<IAdminAuditLog>().Record(Published(Guid.CreateVersion7()));
            context.Widgets.Add(new Widget { Id = Guid.CreateVersion7(), Name = "rolled back" });
            await context.SaveChangesAsync();

            await transaction.RollbackAsync();
        });

        Assert.Empty(await host.AdminAuditAsync());
        Assert.Equal(0, await host.QueryAsync(context => context.Widgets.CountAsync()));
    }

    [Fact]
    public void Every_declared_action_is_named_by_its_own_service_and_says_which_roles_may_take_it()
    {
        Assert.NotEmpty(AdminAuditActions.All);

        foreach (var (name, action) in AdminAuditActions.All)
        {
            Assert.Equal(name, action.Name);
            Assert.Equal($"{action.Service}.{action.Subject}.{action.Verb}", name);
            Assert.True(name.Length <= AdminAuditPolicy.ActionMaxLength, name);
            Assert.NotEmpty(action.Roles);
            Assert.All(action.Roles, role => Assert.Contains(
                role,
                (string[])
                [
                    PlatformRoleNames.Editor, PlatformRoleNames.TestKitchen, PlatformRoleNames.Moderator,
                    PlatformRoleNames.PlatformAdmin, PlatformRoleNames.Writer, PlatformRoleNames.Publisher,
                ],
                StringComparer.Ordinal));
        }

        // The four services that record anything today — Catalog's and Recipes' editors (RP.3.1), Community's
        // moderators (RP.3.2) and the editorial desk (AD-01, RP.4.1) — and nothing is declared for a service with no
        // route.
        Assert.Equal(
            ["catalog", "commerce", "community", "editorial", "recipes"],
            AdminAuditActions.All.Values.Select(action => action.Service).Distinct().Order(StringComparer.Ordinal));
    }
}

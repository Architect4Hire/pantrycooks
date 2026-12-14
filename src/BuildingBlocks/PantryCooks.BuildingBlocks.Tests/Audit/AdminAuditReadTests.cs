using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.BuildingBlocks.Tests.Analytics;
using PantryCooks.BuildingBlocks.Tests.Fixtures;

namespace PantryCooks.BuildingBlocks.Tests.Audit;

/// <summary>
/// The read view every service answers the same way (RP.3.1, AD-09): its own rows, newest first, narrowed by the
/// catalogue's own vocabulary and paged by a cursor it wrote itself.
/// </summary>
public class AdminAuditReadTests
{
    private static readonly Guid Editor = Guid.CreateVersion7();
    private static readonly Guid Tester = Guid.CreateVersion7();

    private static Task<ServiceTestHost<WidgetsDbContext>> HostAsync(Guid actor, params string[] roles) =>
        ServiceTestHost<WidgetsDbContext>.CreateAsync(
            "Recipes",
            services => services.Replace(ServiceDescriptor.Scoped<ICurrentCaller>(_ => FakeCaller.Staff(actor, roles))));

    private static Task RecordAsync(ServiceTestHost<WidgetsDbContext> host, AdminAuditEntryDraft entry) =>
        host.InScopeAsync(async provider =>
        {
            provider.GetRequiredService<IAdminAuditLog>().Record(entry);
            await provider.GetRequiredService<WidgetsDbContext>().SaveChangesAsync();
        });

    private static Task<OperationResultOf> ReadAsync(ServiceTestHost<WidgetsDbContext> host, AdminAuditQuery query) =>
        host.InScopeAsync(async provider =>
        {
            var result = await provider.GetRequiredService<IAdminAuditFacade>().ReadAsync(query, CancellationToken.None);
            return new OperationResultOf(result.Succeeded, result.Value, result.Error?.Code, result.Error?.FieldErrors.Keys.FirstOrDefault());
        });

    private sealed record OperationResultOf(bool Succeeded, AdminAuditPageServiceModel? Page, string? Code, string? Field);

    /// <summary>Three actions on two recipes, a minute apart, so order and filters have something to say.</summary>
    private static async Task<(Guid Stew, Guid Pie)> KitchenAsync(ServiceTestHost<WidgetsDbContext> host)
    {
        var stew = Guid.CreateVersion7();
        var pie = Guid.CreateVersion7();

        await RecordAsync(host, new AdminAuditEntryDraft(
            AdminAuditActions.RecipeCreated, AdminAuditSubject.Of(stew, "winter-stew"), To: "draft"));

        host.Clock.Advance(TimeSpan.FromMinutes(1));
        await RecordAsync(host, new AdminAuditEntryDraft(
            AdminAuditActions.RecipeCreated, AdminAuditSubject.Of(pie, "apple-pie"), To: "draft"));

        host.Clock.Advance(TimeSpan.FromMinutes(1));
        await RecordAsync(host, new AdminAuditEntryDraft(
            AdminAuditActions.RecipePublished, AdminAuditSubject.Of(stew, "winter-stew"), From: "draft", To: "published"));

        return (stew, pie);
    }

    [Fact]
    public async Task The_view_answers_this_services_own_actions_newest_first()
    {
        await using var host = await HostAsync(Editor, PlatformRoleNames.Editor);
        var (stew, _) = await KitchenAsync(host);

        var read = await ReadAsync(host, new AdminAuditQuery());

        Assert.True(read.Succeeded, read.Code);
        Assert.Equal(
            [AdminAuditActions.RecipePublished, AdminAuditActions.RecipeCreated, AdminAuditActions.RecipeCreated],
            read.Page!.Items.Select(entry => entry.Action));
        Assert.Equal(stew, read.Page.Items[0].SubjectId);
        Assert.Null(read.Page.NextCursor);
    }

    [Fact]
    public async Task A_page_carries_a_cursor_that_reads_on_from_exactly_where_it_stopped()
    {
        await using var host = await HostAsync(Editor, PlatformRoleNames.Editor);
        await KitchenAsync(host);

        var first = await ReadAsync(host, new AdminAuditQuery(Limit: 2));
        Assert.NotNull(first.Page!.NextCursor);
        Assert.Equal(2, first.Page.Items.Count);

        var next = await ReadAsync(host, new AdminAuditQuery(Cursor: first.Page.NextCursor, Limit: 2));
        var last = Assert.Single(next.Page!.Items);
        Assert.Null(next.Page.NextCursor);

        // Every row once, in one order: the two pages together are the whole log.
        Assert.Equal(3, first.Page.Items.Concat([last]).Select(entry => entry.Id).Distinct().Count());
    }

    [Fact]
    public async Task One_record_s_whole_history_is_read_by_its_id()
    {
        await using var host = await HostAsync(Editor, PlatformRoleNames.Editor);
        var (stew, pie) = await KitchenAsync(host);

        var read = await ReadAsync(host, new AdminAuditQuery(SubjectId: stew));

        Assert.Equal(2, read.Page!.Items.Count);
        Assert.All(read.Page.Items, entry => Assert.Equal(stew, entry.SubjectId));
        Assert.Single((await ReadAsync(host, new AdminAuditQuery(SubjectId: pie))).Page!.Items);
    }

    [Fact]
    public async Task One_action_one_subject_kind_and_one_account_are_each_read_on_their_own()
    {
        await using var host = await HostAsync(Editor, PlatformRoleNames.Editor);
        await KitchenAsync(host);

        Assert.Single((await ReadAsync(host, new AdminAuditQuery(Action: AdminAuditActions.RecipePublished))).Page!.Items);
        Assert.Equal(3, (await ReadAsync(host, new AdminAuditQuery(Subject: AdminAuditActions.Subjects.Recipe))).Page!.Items.Count);
        Assert.Equal(3, (await ReadAsync(host, new AdminAuditQuery(Actor: Editor))).Page!.Items.Count);
        Assert.Empty((await ReadAsync(host, new AdminAuditQuery(Actor: Tester))).Page!.Items);
    }

    [Fact]
    public async Task A_range_answers_what_happened_inside_it_and_nothing_either_side()
    {
        await using var host = await HostAsync(Editor, PlatformRoleNames.Editor);
        var start = host.Clock.UtcNow;
        await KitchenAsync(host);

        // The first action only: from its own instant, up to but not including the second.
        var read = await ReadAsync(host, new AdminAuditQuery(From: start, To: start.AddMinutes(1)));

        var only = Assert.Single(read.Page!.Items);
        Assert.Equal("winter-stew", only.SubjectKey);
        Assert.Equal(start, only.At);
    }

    [Theory]
    [InlineData("recipes.recipe.deleted", null, null, null, "action")]
    [InlineData(null, "ingredient", null, null, "subject")]
    [InlineData(null, null, "not-a-cursor", null, "cursor")]
    [InlineData(null, null, null, 0, "limit")]
    [InlineData(null, null, null, 1_000, "limit")]
    public async Task A_question_the_log_cannot_answer_is_refused_with_its_code_and_the_field_it_is_about(
        string? action, string? subject, string? cursor, int? limit, string field)
    {
        await using var host = await HostAsync(Editor, PlatformRoleNames.Editor);
        await KitchenAsync(host);

        var read = await ReadAsync(host, new AdminAuditQuery(Action: action, Subject: subject, Cursor: cursor, Limit: limit));

        Assert.False(read.Succeeded);
        Assert.Equal(AdminAuditErrorCodes.QueryInvalid, read.Code);
        Assert.Equal(field, read.Field);
    }

    [Fact]
    public async Task A_range_that_ends_before_it_starts_is_refused()
    {
        await using var host = await HostAsync(Editor, PlatformRoleNames.Editor);
        var now = host.Clock.UtcNow;

        var read = await ReadAsync(host, new AdminAuditQuery(From: now, To: now.AddMinutes(-1)));

        Assert.False(read.Succeeded);
        Assert.Equal(("to", AdminAuditErrorCodes.QueryInvalid), (read.Field, read.Code));
    }

    [Fact]
    public async Task Another_services_action_is_answered_by_naming_that_service_not_by_a_blank_page()
    {
        await using var host = await HostAsync(Editor, PlatformRoleNames.Editor);

        var read = await ReadAsync(host, new AdminAuditQuery(Action: AdminAuditActions.IngredientRetired));

        Assert.False(read.Succeeded);
        Assert.Equal("action", read.Field);
    }
}

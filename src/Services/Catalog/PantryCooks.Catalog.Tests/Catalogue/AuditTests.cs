using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Catalog.Domain.Facade;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Tests.Support;

namespace PantryCooks.Catalog.Tests.Catalogue;

/// <summary>
/// Who changed the catalogue, which RP.0.9 deliberately did not record (PC-62) and RP.3.1 does (AD-09): every
/// editors' write is in the admin audit log, a refused one is not, and a deleted editor's name comes off the actions
/// while the actions stay.
/// </summary>
public sealed class AuditTests
{
    private static CancellationToken None => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Creating_saving_retiring_and_reinstating_an_ingredient_are_each_recorded_as_the_editor()
    {
        await using var catalog = await CatalogHost.CreateAsync();

        var created = await catalog.CreatedAsync(Ingredients.New("red-onion", "red onion", "red onions"));

        catalog.Host.Clock.Advance(TimeSpan.FromSeconds(1));
        var saved = await catalog.Admin(admin => admin.SaveAsync(
            created.Id, Ingredients.Save(created, save => save with { Aisle = "other" }), None));
        Assert.True(saved.Succeeded, saved.Error?.Code);

        catalog.Host.Clock.Advance(TimeSpan.FromSeconds(1));
        var retired = await catalog.Admin(admin => admin.RetireAsync(
            created.Id, new IngredientStateViewModel(saved.Value!.Version), None));
        Assert.True(retired.Succeeded, retired.Error?.Code);

        catalog.Host.Clock.Advance(TimeSpan.FromSeconds(1));
        var reinstated = await catalog.Admin(admin => admin.ReinstateAsync(
            created.Id, new IngredientStateViewModel(retired.Value!.Version), None));
        Assert.True(reinstated.Succeeded, reinstated.Error?.Code);

        var rows = await catalog.Host.AdminAuditAsync();

        Assert.Equal(
            [
                AdminAuditActions.IngredientCreated,
                AdminAuditActions.IngredientSaved,
                AdminAuditActions.IngredientRetired,
                AdminAuditActions.IngredientReinstated,
            ],
            rows.Select(row => row.Action));

        Assert.All(rows, row => Assert.Equal(
            ("catalog", "ingredient", created.Id, "red-onion", catalog.EditorAccountId, PlatformRoleNames.Editor),
            (row.Service, row.Subject, row.SubjectId, row.SubjectKey, row.ActorAccountId, row.ActorRole)));

        // Retiring and reinstating say which way the ingredient went.
        Assert.Equal(
            [(IngredientStatuses.Active, IngredientStatuses.Retired), (IngredientStatuses.Retired, IngredientStatuses.Active)],
            rows.Skip(2).Select(row => (row.FromState, row.ToState)));
    }

    [Fact]
    public async Task A_merge_is_recorded_on_the_ingredient_that_goes_and_names_the_one_it_went_into()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var source = await catalog.CreatedAsync(Ingredients.New("spring-onion", "spring onion"));
        var target = await catalog.CreatedAsync(Ingredients.New("scallion", "scallion"));

        catalog.Host.Clock.Advance(TimeSpan.FromSeconds(1));
        var merged = await catalog.Admin(admin => admin.MergeAsync(
            source.Id, new MergeIngredientViewModel(source.Version, target.Id, target.Version), None));
        Assert.True(merged.Succeeded, merged.Error?.Code);

        var row = Assert.Single(await catalog.Host.AdminAuditAsync(), entry => entry.Action == AdminAuditActions.IngredientMerged);
        Assert.Equal(
            (source.Id, "spring-onion", IngredientStatuses.Active, $"{IngredientStatuses.Merged}:scallion"),
            (row.SubjectId, row.SubjectKey, row.FromState, row.ToState));
    }

    [Fact]
    public async Task A_write_the_catalogue_refuses_records_nothing()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var created = await catalog.CreatedAsync(Ingredients.New("red-onion", "red onion"));
        var before = (await catalog.Host.AdminAuditAsync()).Count;

        // A key another ingredient holds, a stale save, and a merge into itself: each refuses.
        Assert.False((await catalog.CreateAsync(Ingredients.New("red-onion", "red onion again"))).Succeeded);
        Assert.False((await catalog.Admin(admin => admin.SaveAsync(
            created.Id, Ingredients.Save(created, save => save with { Version = created.Version + 7 }), None))).Succeeded);
        Assert.False((await catalog.Admin(admin => admin.MergeAsync(
            created.Id, new MergeIngredientViewModel(created.Version, created.Id, created.Version), None))).Succeeded);

        Assert.Equal(before, (await catalog.Host.AdminAuditAsync()).Count);
    }

    [Fact]
    public async Task A_deleted_editors_name_comes_off_the_actions_and_Catalog_answers_the_deletion()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        await catalog.CreatedAsync(Ingredients.New("red-onion", "red onion"));
        Assert.Equal(catalog.EditorAccountId, Assert.Single(await catalog.Host.AdminAuditAsync()).ActorAccountId);

        var anonymised = await catalog.Host.InScopeAsync(provider => provider.GetRequiredService<ICatalogErasureFacade>()
            .EraseAccountAsync(catalog.EditorAccountId.ToString(), None));

        Assert.Equal(1, anonymised);

        // The action stays and says what was done to which ingredient; it no longer says by whom.
        var row = Assert.Single(await catalog.Host.AdminAuditAsync());
        Assert.Null(row.ActorAccountId);
        Assert.Equal((AdminAuditActions.IngredientCreated, "red-onion"), (row.Action, row.SubjectKey));

        // And Identity is told, in the erasure's own transaction (PC-53).
        var answer = Assert.Single(await catalog.Host.OutboxAsync(), message =>
            message.EventType == "Catalog.AccountDataErased.v1");
        Assert.Equal(catalog.EditorAccountId.ToString(), answer.AccountId);
    }

    [Fact]
    public async Task An_editor_who_changed_nothing_is_still_answered_for()
    {
        // Identity is owed a reply from every participating service, and "nothing to erase" is a complete answer.
        await using var catalog = await CatalogHost.CreateAsync();

        var anonymised = await catalog.Host.InScopeAsync(provider => provider.GetRequiredService<ICatalogErasureFacade>()
            .EraseAccountAsync(Guid.CreateVersion7().ToString(), None));

        Assert.Equal(0, anonymised);
        Assert.Single(await catalog.Host.OutboxAsync(), message => message.EventType == "Catalog.AccountDataErased.v1");
    }

    [Fact]
    public async Task The_deletion_is_handled_once_however_often_it_is_delivered()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        await catalog.CreatedAsync(Ingredients.New("red-onion", "red onion"));
        var editor = catalog.EditorAccountId.ToString();

        var delivered = Guid.CreateVersion7();
        var first = await catalog.DeliverDeletionAsync(editor, envelope => envelope.MessageId = delivered);
        var again = await catalog.DeliverDeletionAsync(editor, envelope => envelope.MessageId = delivered);

        Assert.Equal(DeliveryKind.Completed, first.Kind);
        Assert.Equal(DeliveryKind.Completed, again.Kind);

        // The inbox is what makes a delivery happen once: one answer, not two.
        Assert.Single(await catalog.Host.OutboxAsync(), message => message.EventType == "Catalog.AccountDataErased.v1");
        Assert.Null(Assert.Single(await catalog.Host.AdminAuditAsync()).ActorAccountId);
    }

    [Fact]
    public async Task An_account_id_the_message_got_wrong_is_dead_lettered_rather_than_retried_for_ever()
    {
        await using var catalog = await CatalogHost.CreateAsync();

        var delivery = await catalog.DeliverDeletionAsync("not-an-account");

        Assert.Equal(DeliveryKind.DeadLettered, delivery.Kind);
        Assert.Empty(await catalog.Host.OutboxAsync());
    }

    [Fact]
    public async Task An_account_id_that_is_not_one_is_refused_rather_than_erased()
    {
        await using var catalog = await CatalogHost.CreateAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => catalog.Host.InScopeAsync(
            provider => provider.GetRequiredService<ICatalogErasureFacade>().EraseAccountAsync("not-an-account", None)));
    }
}

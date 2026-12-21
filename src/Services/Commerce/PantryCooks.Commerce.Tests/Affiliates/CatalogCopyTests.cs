using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Commerce.Contracts;
using PantryCooks.Commerce.Domain.Managers.CatalogSubjects;
using PantryCooks.Commerce.Tests.Support;
using PantryCooks.Identity.Contracts;

namespace PantryCooks.Commerce.Tests.Affiliates;

/// <summary>Commerce's copy of Catalog's equipment and ingredients, kept by its events and its startup read.</summary>
public sealed class CatalogCopyTests
{
    private static Task<List<CatalogSubject>> HeldAsync(CommerceHost commerce) =>
        commerce.Host.QueryAsync(context => context.CatalogSubjects.AsNoTracking().OrderBy(subject => subject.Key).ToListAsync());

    [Fact]
    public async Task Only_equipment_is_kept_of_the_taxonomy()
    {
        await using var commerce = await CommerceHost.CreateAsync();
        var cuisine = new TaxonomyTermChangedV1(
            Guid.CreateVersion7(), TaxonomyFacets.Cuisine, "italian", TaxonomyTermStates.Active, 1, [new(TaxonomyLocales.Default, "Italian")]);

        Assert.Equal(DeliveryKind.Completed, (await commerce.Host.DeliverAsync(cuisine)).Kind);
        await commerce.EquipmentAsync("wok");

        Assert.Equal("wok", Assert.Single(await HeldAsync(commerce)).Key);
    }

    [Fact]
    public async Task An_older_fact_delivered_late_changes_nothing()
    {
        await using var commerce = await CommerceHost.CreateAsync();
        var wok = await commerce.EquipmentAsync("wok", "Carbon wok", version: 3);
        await commerce.EquipmentAsync("wok", "Wok", version: 2, id: wok);

        var held = Assert.Single(await HeldAsync(commerce));
        Assert.Equal(("Carbon wok", 3), (held.Name, held.Version));
    }

    [Fact]
    public async Task A_redelivered_message_is_taken_once()
    {
        await using var commerce = await CommerceHost.CreateAsync();
        var term = Subjects.Equipment("wok");
        var messageId = Guid.CreateVersion7();

        await commerce.Host.DeliverAsync(term, envelope => envelope.MessageId = messageId);
        var again = await commerce.Host.DeliverAsync(term, envelope => envelope.MessageId = messageId);

        Assert.Equal(DeliveryKind.Completed, again.Kind);
        Assert.Equal(1, await commerce.Host.InboxCountAsync());
        Assert.Single(await HeldAsync(commerce));
    }

    [Fact]
    public async Task A_fact_that_cannot_be_kept_is_dead_lettered_with_its_reason()
    {
        await using var commerce = await CommerceHost.CreateAsync();
        var id = Guid.CreateVersion7();

        foreach (var term in new[]
        {
            Subjects.Equipment("wok", id: Guid.Empty),
            Subjects.Equipment("wok", version: 0),
            Subjects.Equipment(new string('a', 101), "Wok"),
            Subjects.Equipment("wok", state: TaxonomyTermStates.Merged),
            Subjects.Equipment("wok", state: TaxonomyTermStates.Merged, id: id, into: id),
        })
        {
            Assert.Equal(DeliveryKind.DeadLettered, (await commerce.Host.DeliverAsync(term)).Kind);
        }

        Assert.Equal(DeliveryKind.DeadLettered, (await commerce.Host.DeliverAsync(Subjects.Ingredient("salt", version: 0))).Kind);
        Assert.Empty(await HeldAsync(commerce));
    }

    [Fact]
    public async Task The_startup_read_fills_the_copy_page_by_page_and_never_undoes_a_newer_event()
    {
        await using var commerce = await CommerceHost.CreateAsync();
        var wok = await commerce.EquipmentAsync("wok", "Carbon wok", version: 5);
        commerce.Catalog.Equipment.AddRange(
        [
            new(wok, AffiliateSubjectKinds.Equipment, "wok", "Wok", TaxonomyTermStates.Active, null, 4),
            new(Guid.CreateVersion7(), AffiliateSubjectKinds.Equipment, "grill", "Grill", TaxonomyTermStates.Active, null, 1),
        ]);
        commerce.Catalog.IngredientPages.Add([new(Guid.CreateVersion7(), AffiliateSubjectKinds.Ingredient, "salt", "salt", IngredientStates.Active, null, 1)]);
        commerce.Catalog.IngredientPages.Add(
        [
            new(Guid.CreateVersion7(), AffiliateSubjectKinds.Ingredient, "sumac", "sumac", IngredientStates.Active, null, 1),

            // One bad row is skipped, not the page.
            new(Guid.Empty, AffiliateSubjectKinds.Ingredient, "bad", "bad", IngredientStates.Active, null, 1),
        ]);

        Assert.Equal(3, await commerce.BackfillAsync());
        Assert.Equal(["Grill", "salt", "sumac", "Carbon wok"], (await HeldAsync(commerce)).Select(subject => subject.Name));

        // Again changes nothing, and an unreachable Catalog throws so the host tries again.
        Assert.Equal(0, await commerce.BackfillAsync());
        commerce.Catalog.Failure = new HttpRequestException("Catalog is down.");
        await Assert.ThrowsAsync<HttpRequestException>(() => commerce.BackfillAsync());
    }
}

/// <summary>Commerce's part of an account's deletion (PC-53).</summary>
public sealed class ErasureTests
{
    private static async Task<List<OutboxRow>> AnswersAsync(CommerceHost commerce) =>
        [.. (await commerce.Host.OutboxAsync()).Where(row => row.EventType == "Commerce.AccountDataErased.v1")];

    [Fact]
    public async Task A_deleted_editors_links_stay_and_the_log_loses_only_them()
    {
        await using var commerce = await CommerceHost.CreateAsync();
        var pot = await commerce.EquipmentAsync("dutch-oven");
        await commerce.LinkedAsync(pot, product: "Theirs");
        commerce.As(BuildingBlocks.Auth.PlatformRoleNames.Editor);
        await commerce.LinkedAsync(pot, product: "Somebody else's");

        var delivered = await commerce.Host.DeliverAsync(
            new AccountDeletionRequestedV1(commerce.EditorAccountId.ToString(), commerce.Host.Clock.UtcNow));
        Assert.Equal(DeliveryKind.Completed, delivered.Kind);

        var rows = await commerce.Host.AdminAuditAsync();
        Assert.Equal(2, rows.Count);
        Assert.Null(rows[0].ActorAccountId);
        Assert.NotNull(rows[1].ActorAccountId);
        Assert.Equal(2, await commerce.Host.QueryAsync(context => context.AffiliateLinks.CountAsync()));

        var answer = JsonSerializer.Deserialize<Contracts.AccountDataErasedV1>(
            Assert.Single(await AnswersAsync(commerce)).Body, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Equal(commerce.EditorAccountId.ToString(), answer.AccountId);
    }

    [Fact]
    public async Task An_account_that_never_changed_a_link_still_answers_and_a_bad_id_is_dead_lettered()
    {
        await using var commerce = await CommerceHost.CreateAsync();

        var stranger = new AccountDeletionRequestedV1(Guid.CreateVersion7().ToString(), commerce.Host.Clock.UtcNow);
        Assert.Equal(DeliveryKind.Completed, (await commerce.Host.DeliverAsync(stranger)).Kind);
        Assert.Single(await AnswersAsync(commerce));

        var bad = new AccountDeletionRequestedV1("not-an-account", commerce.Host.Clock.UtcNow);
        Assert.Equal(DeliveryKind.DeadLettered, (await commerce.Host.DeliverAsync(bad)).Kind);
        Assert.Single(await AnswersAsync(commerce));
    }
}

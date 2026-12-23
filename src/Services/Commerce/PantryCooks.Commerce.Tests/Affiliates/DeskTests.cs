using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Commerce.Contracts;
using PantryCooks.Commerce.Domain;
using PantryCooks.Commerce.Domain.Data;
using PantryCooks.Commerce.Domain.Managers.Affiliates;
using PantryCooks.Commerce.Tests.Support;

namespace PantryCooks.Commerce.Tests.Affiliates;

/// <summary>The editors' links (GR-09, RP.4.6): what may be written, what a refusal leaves, and what the log says.</summary>
public sealed class DeskTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_link_is_written_as_the_editor_gave_it_and_is_on_at_once()
    {
        await using var commerce = await CommerceHost.CreateAsync();
        var pot = await commerce.EquipmentAsync("dutch-oven");

        var link = await commerce.LinkedAsync(pot, product: "  Lodge pot  ", retailer: " Amazon ", url: " https://shop.example.com/p?tag=x-20&ref=a%20b ");

        Assert.Equal(("Lodge pot", "Amazon", "https://shop.example.com/p?tag=x-20&ref=a%20b"), (link.Product, link.Retailer, link.Url));
        Assert.Equal((pot, "Dutch oven", true), (link.SubjectId, link.Subject, link.SubjectOffered));
        Assert.Equal((AffiliateLinkStates.Active, 1, true, true), (link.State, link.Version, link.OnRecipes, link.Editable));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("shop.example.com/pot")]
    [InlineData("http://shop.example.com/pot")]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,hello")]
    [InlineData("//shop.example.com/pot")]
    [InlineData("https://someone:secret@shop.example.com/pot")]
    [InlineData("https://shop.example.com:8443/pot")]
    [InlineData("https://127.0.0.1/pot")]
    [InlineData("https://localhost/pot")]
    [InlineData("https://shop.example.com/a pot")]
    [InlineData("https://shop.example.com/a\npot")]
    public async Task An_address_a_public_page_must_not_link_to_is_refused(string? url)
    {
        await using var commerce = await CommerceHost.CreateAsync();
        var pot = await commerce.EquipmentAsync("dutch-oven");

        var refused = await commerce.Desk(desk => desk.CreateAsync(
            new CreateAffiliateLinkViewModel(AffiliateSubjectKinds.Equipment, pot, "A pot", "A shop", url), Cancel));

        CommerceHost.Refused(refused, AffiliateErrorCodes.Invalid, "url");
    }

    [Fact]
    public async Task An_address_longer_than_the_column_is_refused_rather_than_cut()
    {
        await using var commerce = await CommerceHost.CreateAsync();
        var pot = await commerce.EquipmentAsync("dutch-oven");
        var start = "https://shop.example.com/";

        Task<BuildingBlocks.Results.OperationResult<AffiliateLinkDeskServiceModel>> Create(int length) =>
            commerce.Desk(desk => desk.CreateAsync(
                new CreateAffiliateLinkViewModel(
                    AffiliateSubjectKinds.Equipment, pot, "A pot", "A shop", start + new string('a', length - start.Length)),
                Cancel));

        Assert.True((await Create(AffiliateLimits.Url)).Succeeded);
        CommerceHost.Refused(await Create(AffiliateLimits.Url + 1), AffiliateErrorCodes.Invalid, "url");
    }

    [Fact]
    public async Task Every_field_that_is_wrong_is_named_at_once_and_nothing_is_written()
    {
        await using var commerce = await CommerceHost.CreateAsync();

        CommerceHost.Refused(
            await commerce.Desk(desk => desk.CreateAsync(new CreateAffiliateLinkViewModel("cuisine", null, " ", new string('a', 61), "x"), Cancel)),
            AffiliateErrorCodes.Invalid, "product", "retailer", "subjectKind", "url");

        Assert.Empty(await commerce.Host.AdminAuditAsync());
        Assert.Empty((await commerce.Desk(desk => desk.ListAsync(null, null, null, null, null, Cancel))).Value!.Links);
    }

    [Fact]
    public async Task A_link_is_only_ever_for_something_catalog_offers()
    {
        await using var commerce = await CommerceHost.CreateAsync();
        var retired = await commerce.EquipmentAsync("fondue-set", state: TaxonomyTermStates.Retired);
        var pot = await commerce.EquipmentAsync("dutch-oven");
        var merged = await commerce.EquipmentAsync("casserole-pot", state: TaxonomyTermStates.Merged, into: pot);
        var pepper = await commerce.IngredientAsync("black-pepper");

        // Unknown, retired, merged away, and one that is an ingredient and not equipment.
        foreach (var subject in new[] { Guid.CreateVersion7(), retired, merged, pepper })
        {
            var refused = await commerce.Desk(desk => desk.CreateAsync(
                new CreateAffiliateLinkViewModel(AffiliateSubjectKinds.Equipment, subject, "A pot", "A shop", "https://shop.example.com/p"), Cancel));

            CommerceHost.Refused(refused, AffiliateErrorCodes.Invalid, "subjectId");
        }
    }

    [Fact]
    public async Task A_link_for_something_retired_since_can_still_be_put_right_but_shows_on_no_recipe()
    {
        await using var commerce = await CommerceHost.CreateAsync();
        var pot = await commerce.EquipmentAsync("dutch-oven");
        var link = await commerce.LinkedAsync(pot);
        await commerce.EquipmentAsync("dutch-oven", state: TaxonomyTermStates.Retired, version: 2, id: pot);

        var saved = await commerce.Desk(desk => desk.SaveAsync(
            link.Id,
            new SaveAffiliateLinkViewModel(link.Version, link.SubjectKind, link.SubjectId, link.Product, link.Retailer, "https://shop.example.com/new"),
            Cancel));

        Assert.True(saved.Succeeded, saved.Error?.Code);
        Assert.Equal(("https://shop.example.com/new", false, false), (saved.Value!.Url, saved.Value.SubjectOffered, saved.Value.OnRecipes));
    }

    [Fact]
    public async Task A_link_whose_subject_was_merged_is_read_and_saved_as_the_survivors()
    {
        await using var commerce = await CommerceHost.CreateAsync();
        var casserole = await commerce.EquipmentAsync("casserole-pot");
        var pot = await commerce.EquipmentAsync("dutch-oven");
        var link = await commerce.LinkedAsync(casserole);
        await commerce.EquipmentAsync("casserole-pot", state: TaxonomyTermStates.Merged, version: 2, id: casserole, into: pot);

        var read = (await commerce.Desk(desk => desk.GetAsync(link.Id, Cancel))).Value!;
        Assert.Equal((pot, "Dutch oven", true, true), (read.SubjectId, read.Subject, read.SubjectOffered, read.OnRecipes));

        // The form sends back what it was shown.
        var saved = await commerce.Desk(desk => desk.SaveAsync(
            link.Id, new SaveAffiliateLinkViewModel(read.Version, read.SubjectKind, read.SubjectId, "A pot", read.Retailer, read.Url), Cancel));
        Assert.True(saved.Succeeded, saved.Error?.Code);
        Assert.Equal((pot, 2), (saved.Value!.SubjectId, saved.Value.Version));
    }

    [Fact]
    public async Task A_change_from_an_older_reading_is_refused_and_writes_nothing()
    {
        await using var commerce = await CommerceHost.CreateAsync();
        var link = await commerce.LinkedAsync(await commerce.EquipmentAsync("dutch-oven"));
        await commerce.TurnedOffAsync(link);
        var recorded = (await commerce.Host.AdminAuditAsync()).Count;

        var save = new SaveAffiliateLinkViewModel(link.Version, link.SubjectKind, link.SubjectId, "Another", link.Retailer, link.Url);
        CommerceHost.Refused(await commerce.Desk(desk => desk.SaveAsync(link.Id, save, Cancel)), AffiliateErrorCodes.Stale, "version");
        CommerceHost.Refused(
            await commerce.Desk(desk => desk.TurnOnAsync(link.Id, new AffiliateLinkStateViewModel(link.Version), Cancel)),
            AffiliateErrorCodes.Stale, "version");
        CommerceHost.Refused(
            await commerce.Desk(desk => desk.TurnOnAsync(link.Id, new AffiliateLinkStateViewModel(null), Cancel)),
            AffiliateErrorCodes.Invalid, "version");
        CommerceHost.Refused(await commerce.Desk(desk => desk.SaveAsync(Guid.CreateVersion7(), save, Cancel)), AffiliateErrorCodes.NotFound);

        var read = (await commerce.Desk(desk => desk.GetAsync(link.Id, Cancel))).Value!;
        Assert.Equal((link.Product, AffiliateLinkStates.Off, 2), (read.Product, read.State, read.Version));
        Assert.Equal(recorded, (await commerce.Host.AdminAuditAsync()).Count);
    }

    [Fact]
    public async Task A_change_that_loses_the_race_in_the_database_is_stale_and_leaves_no_row_in_the_log()
    {
        await using var commerce = await CommerceHost.CreateAsync();
        var link = await commerce.LinkedAsync(await commerce.EquipmentAsync("dutch-oven"));
        var recorded = (await commerce.Host.AdminAuditAsync()).Count;

        // Somebody else commits between this change's read and its write, which no check in memory can see.
        var outcome = await commerce.Host.InScopeAsync(provider =>
        {
            var context = provider.GetRequiredService<CommerceDbContext>();
            return provider.GetRequiredService<IAffiliateLinkDataLayer>().ChangeAsync(
                link.Id,
                link.Version,
                changed =>
                {
                    context.AffiliateLinks.ExecuteUpdate(set => set.SetProperty(row => row.Version, row => row.Version + 1));
                    changed.Product = "Lost";
                },
                commerce.Host.Clock.UtcNow,
                new AdminAuditEntryDraft(AdminAuditActions.AffiliateLinkSaved, AdminAuditSubject.Of(link.Id, "Lost")),
                Cancel);
        });

        Assert.Equal(AffiliateWriteOutcome.Stale, outcome);
        Assert.Equal(link.Product, (await commerce.Desk(desk => desk.GetAsync(link.Id, Cancel))).Value!.Product);
        Assert.Equal(recorded, (await commerce.Host.AdminAuditAsync()).Count);
    }

    [Fact]
    public async Task Every_change_is_one_row_of_the_log_naming_who_and_a_change_of_nothing_is_none()
    {
        await using var commerce = await CommerceHost.CreateAsync();
        var link = await commerce.LinkedAsync(await commerce.EquipmentAsync("dutch-oven"));

        commerce.Host.Clock.Advance(TimeSpan.FromSeconds(1));
        var saved = (await commerce.Desk(desk => desk.SaveAsync(
            link.Id, new SaveAffiliateLinkViewModel(1, link.SubjectKind, link.SubjectId, "New name", link.Retailer, link.Url), Cancel))).Value!;
        var off = await commerce.TurnedOffAsync(saved);

        // Already off: answered as it is, whatever version was read, and not written down.
        var again = await commerce.Desk(desk => desk.TurnOffAsync(link.Id, new AffiliateLinkStateViewModel(1), Cancel));
        Assert.Equal(off.Version, again.Value!.Version);

        commerce.Host.Clock.Advance(TimeSpan.FromSeconds(1));
        var on = await commerce.Desk(desk => desk.TurnOnAsync(link.Id, new AffiliateLinkStateViewModel(off.Version), Cancel));
        Assert.True(on.Succeeded, on.Error?.Code);

        var rows = await commerce.Host.AdminAuditAsync();
        Assert.Equal(
            [
                AdminAuditActions.AffiliateLinkCreated, AdminAuditActions.AffiliateLinkSaved,
                AdminAuditActions.AffiliateLinkTurnedOff, AdminAuditActions.AffiliateLinkTurnedOn,
            ],
            rows.Select(row => row.Action));
        Assert.All(rows, row => Assert.Equal((commerce.EditorAccountId, PlatformRoleNames.Editor), (row.ActorAccountId, row.ActorRole)));
    }

    [Fact]
    public async Task The_list_is_newest_change_first_narrowed_and_paged()
    {
        await using var commerce = await CommerceHost.CreateAsync();
        var pot = await commerce.EquipmentAsync("dutch-oven");
        var pepper = await commerce.IngredientAsync("black-pepper");
        var first = await commerce.LinkedAsync(pot, product: "First", retailer: "Amazon");
        await commerce.LinkedAsync(pepper, AffiliateSubjectKinds.Ingredient, "Second", "Diaspora");
        await commerce.LinkedAsync(pot, product: "Third", retailer: "Sur La Table");
        await commerce.TurnedOffAsync(first);

        async Task<AffiliateDeskPageServiceModel> List(
            string? state = null, string? kind = null, string? query = null, string? cursor = null, int? limit = null)
        {
            var page = await commerce.Desk(desk => desk.ListAsync(state, kind, query, cursor, limit, Cancel));
            Assert.True(page.Succeeded, page.Error?.Code);
            return page.Value!;
        }

        static IEnumerable<string> Products(AffiliateDeskPageServiceModel page) => page.Links.Select(link => link.Product);

        Assert.Equal(["First", "Third", "Second"], Products(await List()));
        Assert.Equal(["Third", "Second"], Products(await List(AffiliateLinkStates.Active)));
        Assert.Equal(["First"], Products(await List(AffiliateLinkStates.Off)));
        Assert.Equal(["Second"], Products(await List(kind: AffiliateSubjectKinds.Ingredient)));

        // By product, by retailer, and by what it is for.
        Assert.Equal(["Third"], Products(await List(query: "Thi")));
        Assert.Equal(["Second"], Products(await List(query: "Diaspora")));
        Assert.Equal(["First", "Third"], Products(await List(query: "Dutch")));

        var page = await List(limit: 2);
        Assert.Equal(["First", "Third"], Products(page));
        var rest = await List(cursor: page.NextCursor, limit: 2);
        Assert.Equal(["Second"], Products(rest));
        Assert.Null(rest.NextCursor);

        CommerceHost.Refused(
            await commerce.Desk(desk => desk.ListAsync("gone", "cuisine", new string('a', 200), "nonsense", 0, Cancel)),
            AffiliateErrorCodes.DeskInvalid, "cursor", "kind", "limit", "q", "state");
    }

    [Fact]
    public async Task Only_an_editor_is_told_the_links_are_theirs_to_change()
    {
        await using var commerce = await CommerceHost.CreateAsync();
        var link = await commerce.LinkedAsync(await commerce.EquipmentAsync("dutch-oven"));

        foreach (var role in new[] { PlatformRoleNames.Writer, PlatformRoleNames.TestKitchen, PlatformRoleNames.Publisher })
        {
            commerce.As(role);
            Assert.False((await commerce.Desk(desk => desk.GetAsync(link.Id, Cancel))).Value!.Editable);
            Assert.False((await commerce.Desk(desk => desk.ListAsync(null, null, null, null, null, Cancel))).Value!.Editable);
        }

        commerce.AsEditor();
        Assert.True((await commerce.Desk(desk => desk.ListAsync(null, null, null, null, null, Cancel))).Value!.Editable);
    }

    [Fact]
    public async Task The_picker_offers_what_catalog_offers_of_the_kind_asked_for_by_name()
    {
        await using var commerce = await CommerceHost.CreateAsync();
        await commerce.EquipmentAsync("wok");
        await commerce.EquipmentAsync("cast-iron-skillet");
        await commerce.EquipmentAsync("fondue-set", state: TaxonomyTermStates.Retired);
        await commerce.IngredientAsync("cast-sugar");

        var every = await commerce.Desk(desk => desk.SubjectsAsync(AffiliateSubjectKinds.Equipment, null, Cancel));
        var named = await commerce.Desk(desk => desk.SubjectsAsync(AffiliateSubjectKinds.Equipment, "Cast", Cancel));

        Assert.Equal(["Cast iron skillet", "Wok"], every.Value!.Subjects.Select(subject => subject.Name));
        Assert.Equal("cast-iron-skillet", Assert.Single(named.Value!.Subjects).Key);
        CommerceHost.Refused(await commerce.Desk(desk => desk.SubjectsAsync("cuisine", null, Cancel)), AffiliateErrorCodes.DeskInvalid, "kind");
    }
}

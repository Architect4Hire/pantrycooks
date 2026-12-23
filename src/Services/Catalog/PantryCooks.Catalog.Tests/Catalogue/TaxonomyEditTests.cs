using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Catalog.Domain.Business;
using PantryCooks.Catalog.Domain.Data;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Domain.Managers.Taxonomy;
using PantryCooks.Catalog.Tests.Support;

namespace PantryCooks.Catalog.Tests.Catalogue;

/// <summary>
/// The taxonomy's editors (AD-04, RP.4.5): create, rename, write a hub's copy, retire, reinstate and merge — each with
/// its event and its audit row in the one save, and none of the three when it is refused.
/// </summary>
public class TaxonomyEditTests
{
    private const string Lede = "Rye, pickles and butter.";
    private const string Body = "Cold-weather cooking.\n\nMuch of it is preserved in the autumn.";

    private static CancellationToken None => CancellationToken.None;

    private static TaxonomyNameViewModel Named(string name) => new(CatalogHost.Locale, name);

    private static TaxonomyLandingViewModel Words(string? lede = Lede, string? body = Body) => new(CatalogHost.Locale, lede, body);

    private static Task<OperationResult<AdminTaxonomyTermServiceModel>> CreateAsync(
        CatalogHost catalog, string key, string name, string facet = TaxonomyFacets.Cuisine, IReadOnlyList<TaxonomyLandingViewModel?>? landing = null) =>
        catalog.Terms(terms => terms.CreateAsync(new CreateTaxonomyTermViewModel(facet, key, [Named(name)], landing), None));

    private static async Task<AdminTaxonomyTermServiceModel> CreatedAsync(
        CatalogHost catalog, string key, string name, string facet = TaxonomyFacets.Cuisine, IReadOnlyList<TaxonomyLandingViewModel?>? landing = null) =>
        Ok(await CreateAsync(catalog, key, name, facet, landing));

    private static Task<OperationResult<AdminTaxonomyTermServiceModel>> SaveAsync(
        CatalogHost catalog, AdminTaxonomyTermServiceModel term, string name, IReadOnlyList<TaxonomyLandingViewModel?>? landing = null, int? version = null) =>
        catalog.Terms(terms => terms.SaveAsync(term.Id, new SaveTaxonomyTermViewModel(version ?? term.Version, [Named(name)], landing), None));

    private static Task<OperationResult<AdminTaxonomyTermServiceModel>> MergeAsync(
        CatalogHost catalog, AdminTaxonomyTermServiceModel source, AdminTaxonomyTermServiceModel target) =>
        catalog.Terms(terms => terms.MergeAsync(source.Id, new MergeTaxonomyTermViewModel(source.Version, target.Id, target.Version), None));

    private static Task<OperationResult<AdminTaxonomyTermServiceModel>> RetireAsync(CatalogHost catalog, AdminTaxonomyTermServiceModel term) =>
        catalog.Terms(terms => terms.RetireAsync(term.Id, new TaxonomyTermStateViewModel(term.Version), None));

    private static Task<OperationResult<AdminTaxonomyTermServiceModel>> ReinstateAsync(CatalogHost catalog, AdminTaxonomyTermServiceModel term) =>
        catalog.Terms(terms => terms.ReinstateAsync(term.Id, new TaxonomyTermStateViewModel(term.Version), None));

    private static async Task<AdminTaxonomyTermServiceModel> ReadAsync(CatalogHost catalog, Guid id) =>
        Ok(await catalog.Terms(terms => terms.GetAsync(id, None)));

    private static T Ok<T>(OperationResult<T> result)
    {
        Assert.True(result.Succeeded, result.Error?.Code + " " + string.Join("; ", result.Error?.FieldErrors.Select(pair => $"{pair.Key}: {string.Join(" ", pair.Value)}") ?? []));
        return result.Value!;
    }

    private static void Refused<T>(OperationResult<T> result, string code, params string[] fields)
    {
        Assert.False(result.Succeeded);
        Assert.Equal(code, result.Error!.Code);
        Assert.Equal(fields.Order(StringComparer.Ordinal), result.Error.FieldErrors.Keys.Order(StringComparer.Ordinal));
    }

    /// <summary>Every event about a term, oldest version first.</summary>
    private static async Task<List<TaxonomyTermChangedV1>> EventsAsync(CatalogHost catalog, Guid termId) =>
        [.. (await catalog.Host.OutboxAsync())
            .Where(row => row.EventType == "Catalog.TaxonomyTermChanged.v1")
            .Select(row => JsonSerializer.Deserialize<TaxonomyTermChangedV1>(row.Body, MessageEnvelope.JsonOptions)!)
            .Where(message => message.TermId == termId)
            .OrderBy(message => message.Version)];

    /// <summary>What was written so far: the events and the audit rows, which a refused change adds neither of.</summary>
    private static async Task<(int Events, int Recorded)> WrittenAsync(CatalogHost catalog) =>
        ((await catalog.Host.OutboxAsync()).Count, (await catalog.Host.AdminAuditAsync()).Count);

    // ---- Create ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_created_term_is_offered_and_is_born_with_its_event_and_its_audit_row()
    {
        await using var catalog = await CatalogHost.CreateAsync();

        var nordic = await CreatedAsync(catalog, "nordic", "  Nordic ", landing: [Words()]);

        Assert.Equal(("nordic", TaxonomyTermStates.Active, 1, true), (nordic.Key, nordic.State, nordic.Version, nordic.HasHub));
        Assert.Equal(new TaxonomyNameServiceModel(CatalogHost.Locale, "Nordic"), Assert.Single(nordic.Names));
        Assert.Equal(new TaxonomyLandingServiceModel(CatalogHost.Locale, Lede, Body), Assert.Single(nordic.Landing));

        var told = Assert.Single(await EventsAsync(catalog, nordic.Id));
        Assert.Equal((TaxonomyFacets.Cuisine, "nordic", TaxonomyTermStates.Active, 1), (told.Facet, told.Key, told.State, told.Version));
        Assert.Null(told.MergedIntoId);

        // A consumer is given paragraphs: where one ends is this service's rule, read once and here.
        var words = Assert.Single(told.Landing!);
        Assert.Equal(["Cold-weather cooking.", "Much of it is preserved in the autumn."], words.Paragraphs);

        var row = Assert.Single(await catalog.Host.AdminAuditAsync());
        Assert.Equal(
            (AdminAuditActions.TaxonomyTermCreated, nordic.Id, "cuisine/nordic", catalog.EditorAccountId, TaxonomyTermStates.Active),
            (row.Action, row.SubjectId, row.SubjectKey, row.ActorAccountId, row.ToState));

        var offered = Ok(await catalog.Taxonomy(taxonomy => taxonomy.OfferedAsync(TaxonomyFacets.Cuisine, null, None)));
        Assert.Equal(new TaxonomyTermServiceModel("nordic", "Nordic"), Assert.Single(offered.Facets[0].Terms));
    }

    [Fact]
    public async Task Every_problem_with_a_new_term_is_answered_at_once_on_its_own_field()
    {
        await using var catalog = await CatalogHost.CreateAsync();

        var refused = await catalog.Terms(terms => terms.CreateAsync(
            new CreateTaxonomyTermViewModel("flavour", "Nordic Food", [new TaxonomyNameViewModel("fr-FR", "Nordique")]), None));

        Refused(refused, CatalogErrorCodes.TermInvalid, "facet", "key", "names[0].locale");
        Assert.Equal((0, 0), await WrittenAsync(catalog));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("—")]
    [InlineData("Nor\u200Bdic")]
    public async Task A_name_a_person_could_not_read_is_refused(string? name)
    {
        await using var catalog = await CatalogHost.CreateAsync();

        Refused(await CreateAsync(catalog, "nordic", name!), CatalogErrorCodes.TermInvalid, "names[0].name");
    }

    [Fact]
    public async Task A_term_with_no_names_is_asked_for_one()
    {
        await using var catalog = await CatalogHost.CreateAsync();

        Refused(
            await catalog.Terms(terms => terms.CreateAsync(new CreateTaxonomyTermViewModel(TaxonomyFacets.Cuisine, "nordic", null), None)),
            CatalogErrorCodes.TermInvalid,
            "names");
    }

    [Fact]
    public async Task A_key_its_facet_has_ever_used_is_refused_and_the_same_key_in_another_facet_is_not()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var nordic = await CreatedAsync(catalog, "nordic", "Nordic");
        var scandinavian = await CreatedAsync(catalog, "scandinavian", "Scandinavian");
        var retired = await CreatedAsync(catalog, "baltic", "Baltic");
        Ok(await RetireAsync(catalog, retired));
        Ok(await MergeAsync(catalog, scandinavian, nordic));
        var before = await WrittenAsync(catalog);

        // Offered, retired and merged away: each address may still be linked to, and none may come to mean something else.
        foreach (var key in new[] { "nordic", "baltic", "scandinavian" })
        {
            Refused(await CreateAsync(catalog, key, "Something new"), CatalogErrorCodes.TermKeyTaken, "key");
        }

        Assert.Equal(before, await WrittenAsync(catalog));
        Assert.Equal("nordic", (await CreatedAsync(catalog, "nordic", "Nordic", TaxonomyFacets.Occasion)).Key);
    }

    [Fact]
    public async Task A_name_another_offered_term_of_the_facet_has_is_refused_however_it_is_spelled()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var nordic = await CreatedAsync(catalog, "nordic", "Nordic");
        var greek = await CreatedAsync(catalog, "greek", "Greek");

        var created = await CreateAsync(catalog, "nordic-food", "NORDIC");
        Refused(created, CatalogErrorCodes.TermNameTaken, "names[0].name");
        Assert.Contains("nordic", created.Error!.FieldErrors["names[0].name"][0], StringComparison.Ordinal);
        Refused(await SaveAsync(catalog, greek, "nordic"), CatalogErrorCodes.TermNameTaken, "names[0].name");

        // Its own name is its own, and a facet's names are only told apart from each other.
        Ok(await SaveAsync(catalog, nordic, "Nordic"));
        await CreatedAsync(catalog, "nordic", "Nordic", TaxonomyFacets.Occasion);
    }

    // ---- Rename and hub copy -------------------------------------------------------------------------------------

    [Fact]
    public async Task A_rename_changes_the_words_and_never_the_key_and_is_told_as_the_next_version()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var southern = await CreatedAsync(catalog, "southern", "Southern");
        catalog.Host.Clock.Advance(TimeSpan.FromSeconds(1));

        var renamed = Ok(await SaveAsync(catalog, southern, "Southern US"));

        Assert.Equal((southern.Id, "southern", 2), (renamed.Id, renamed.Key, renamed.Version));
        var events = await EventsAsync(catalog, southern.Id);
        Assert.Equal([1, 2], events.Select(message => message.Version));
        Assert.Equal("Southern US", Assert.Single(events[^1].Names).Name);
        Assert.Equal("southern", events[^1].Key);
        Assert.Equal(AdminAuditActions.TaxonomyTermSaved, (await catalog.Host.AdminAuditAsync())[^1].Action);
    }

    [Fact]
    public async Task Copy_left_out_of_a_save_is_kept_and_an_empty_list_clears_it()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var nordic = await CreatedAsync(catalog, "nordic", "Nordic", landing: [Words()]);

        var renamed = Ok(await SaveAsync(catalog, nordic, "Nordic food"));
        Assert.Equal(Lede, Assert.Single(renamed.Landing).Lede);
        Assert.NotNull((await EventsAsync(catalog, nordic.Id))[^1].Landing);

        var rewritten = Ok(await SaveAsync(catalog, renamed, "Nordic food", [Words("Something else.", "One paragraph.")]));
        Assert.Equal(new TaxonomyLandingServiceModel(CatalogHost.Locale, "Something else.", "One paragraph."), Assert.Single(rewritten.Landing));

        var cleared = Ok(await SaveAsync(catalog, rewritten, "Nordic food", []));
        Assert.Empty(cleared.Landing);
        Assert.Null((await EventsAsync(catalog, nordic.Id))[^1].Landing);
        Assert.Equal(0, await catalog.Host.QueryAsync(context => context.TaxonomyTermLandings.CountAsync()));
    }

    [Fact]
    public async Task Copy_is_held_to_its_bounds_each_on_its_own_field()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var nordic = await CreatedAsync(catalog, "nordic", "Nordic");
        var tooMany = string.Join("\n\n", Enumerable.Repeat("A paragraph.", TaxonomyLimits.MaxParagraphs + 1));

        Refused(await SaveAsync(catalog, nordic, "Nordic", [Words(null, " \n\n ")]), CatalogErrorCodes.TermInvalid, "landing[0].lede", "landing[0].body");
        Refused(await SaveAsync(catalog, nordic, "Nordic", [Words(new string('x', TaxonomyLimits.LedeMaxLength + 1))]), CatalogErrorCodes.TermInvalid, "landing[0].lede");
        Refused(await SaveAsync(catalog, nordic, "Nordic", [Words(body: tooMany)]), CatalogErrorCodes.TermInvalid, "landing[0].body");
        Refused(await SaveAsync(catalog, nordic, "Nordic", [Words(body: new string('x', TaxonomyLimits.BodyMaxLength + 1))]), CatalogErrorCodes.TermInvalid, "landing[0].body");
        Refused(await SaveAsync(catalog, nordic, "Nordic", [Words(), Words()]), CatalogErrorCodes.TermInvalid, "landing[1].locale");

        // Exactly at both bounds is within them.
        Ok(await SaveAsync(catalog, nordic, "Nordic", [Words(new string('x', TaxonomyLimits.LedeMaxLength), new string('x', TaxonomyLimits.BodyMaxLength))]));
    }

    [Fact]
    public async Task A_facet_with_no_hubs_has_no_page_to_write_for()
    {
        await using var catalog = await CatalogHost.CreateAsync();

        Refused(await CreateAsync(catalog, "wok", "Wok", TaxonomyFacets.Equipment, [Words()]), CatalogErrorCodes.TermInvalid, "landing");

        var wok = await CreatedAsync(catalog, "wok", "Wok", TaxonomyFacets.Equipment, []);
        Assert.False(wok.HasHub);
        Refused(await SaveAsync(catalog, wok, "Wok", [Words()]), CatalogErrorCodes.TermInvalid, "landing");
    }

    [Fact]
    public void Paragraphs_are_what_stands_between_blank_lines_however_they_were_typed() =>
        Assert.Equal(
            ["One line and its other half.", "Another.", "A last one."],
            TaxonomyRules.Paragraphs("\r\n One line\r\nand its  other half. \r\n \t \r\n\r\nAnother.\n\nA last one.\n\n"));

    // ---- Versions --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_change_from_an_older_version_is_stale_and_writes_nothing()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var nordic = await CreatedAsync(catalog, "nordic", "Nordic");
        var greek = await CreatedAsync(catalog, "greek", "Greek");
        Ok(await SaveAsync(catalog, nordic, "Nordic food"));
        var before = await WrittenAsync(catalog);

        Refused(await SaveAsync(catalog, nordic, "Mine"), CatalogErrorCodes.TermStale);
        Refused(await RetireAsync(catalog, nordic), CatalogErrorCodes.TermStale);
        Refused(await MergeAsync(catalog, nordic, greek), CatalogErrorCodes.TermStale);
        Refused(await MergeAsync(catalog, greek, nordic), CatalogErrorCodes.TermStale);

        // Business reads before it writes, so the loser of a real race is the data layer's to refuse.
        Refused(await SaveAsync(catalog, nordic, "Mine", version: 0), CatalogErrorCodes.TermInvalid, "version");
        Assert.Equal(before, await WrittenAsync(catalog));
        Assert.Equal("Nordic food", Assert.Single((await ReadAsync(catalog, nordic.Id)).Names).Name);
    }

    [Fact]
    public async Task An_id_nobody_has_is_not_found()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var greek = await CreatedAsync(catalog, "greek", "Greek");
        var nobody = greek with { Id = Guid.CreateVersion7() };

        Refused(await catalog.Terms(terms => terms.GetAsync(nobody.Id, None)), CatalogErrorCodes.TermNotFound);
        Refused(await SaveAsync(catalog, nobody, "Nobody"), CatalogErrorCodes.TermNotFound);
        Refused(await RetireAsync(catalog, nobody), CatalogErrorCodes.TermNotFound);
        Refused(await MergeAsync(catalog, nobody, greek), CatalogErrorCodes.TermNotFound);
    }

    // ---- Retire and reinstate ----------------------------------------------------------------------------------------

    [Fact]
    public async Task A_retired_term_is_no_longer_offered_keeps_everything_and_comes_back()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var nordic = await CreatedAsync(catalog, "nordic", "Nordic", landing: [Words()]);

        // The log is read by when each thing was done.
        catalog.Host.Clock.Advance(TimeSpan.FromSeconds(1));
        var retired = Ok(await RetireAsync(catalog, nordic));
        catalog.Host.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal((TaxonomyTermStates.Retired, 2), (retired.State, retired.Version));
        Assert.Empty(Ok(await catalog.Taxonomy(taxonomy => taxonomy.OfferedAsync(TaxonomyFacets.Cuisine, null, None))).Facets[0].Terms);

        var back = Ok(await ReinstateAsync(catalog, retired));
        Assert.Equal((TaxonomyTermStates.Active, 3), (back.State, back.Version));
        Assert.Equal(Lede, Assert.Single(back.Landing).Lede);

        Assert.Equal(
            [TaxonomyTermStates.Active, TaxonomyTermStates.Retired, TaxonomyTermStates.Active],
            (await EventsAsync(catalog, nordic.Id)).Select(message => message.State));
        Assert.Equal(
            [AdminAuditActions.TaxonomyTermCreated, AdminAuditActions.TaxonomyTermRetired, AdminAuditActions.TaxonomyTermReinstated],
            (await catalog.Host.AdminAuditAsync()).Select(row => row.Action));
    }

    [Fact]
    public async Task Retiring_a_retired_term_changes_nothing_and_records_nothing()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var retired = Ok(await RetireAsync(catalog, await CreatedAsync(catalog, "nordic", "Nordic")));
        var before = await WrittenAsync(catalog);

        Assert.Equal(retired.Version, Ok(await RetireAsync(catalog, retired)).Version);
        Assert.Equal(before, await WrittenAsync(catalog));
    }

    [Fact]
    public async Task A_term_whose_name_was_taken_while_it_was_away_does_not_come_back_beside_the_other()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var retired = Ok(await RetireAsync(catalog, await CreatedAsync(catalog, "nordic", "Nordic")));
        await CreatedAsync(catalog, "nordic-food", "Nordic");

        Refused(await ReinstateAsync(catalog, retired), CatalogErrorCodes.TermNameTaken, "names[0].name");

        // Renamed while it is still away, it comes back.
        var renamed = Ok(await SaveAsync(catalog, retired, "Old Nordic"));
        Ok(await ReinstateAsync(catalog, renamed));
    }

    // ---- Merge -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_merge_leaves_one_term_offered_and_tells_every_consumer_what_the_other_stands_for()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var scandinavian = await CreatedAsync(catalog, "scandinavian", "Scandinavian", landing: [Words("Old words.", "Old.")]);
        var nordic = await CreatedAsync(catalog, "nordic", "Nordic", landing: [Words()]);

        var left = Ok(await MergeAsync(catalog, scandinavian, nordic));

        // The survivor is answered, with its own words: nothing of the other's is mixed into them.
        Assert.Equal((nordic.Id, "nordic", TaxonomyTermStates.Active), (left.Id, left.Key, left.State));
        Assert.Equal("Nordic", Assert.Single(left.Names).Name);
        Assert.Equal(Lede, Assert.Single(left.Landing).Lede);

        var gone = await ReadAsync(catalog, scandinavian.Id);
        Assert.Equal(TaxonomyTermStates.Merged, gone.State);
        Assert.Equal(new TaxonomyMergedIntoServiceModel(nordic.Id, "nordic", "Nordic"), gone.MergedInto);

        var told = (await EventsAsync(catalog, scandinavian.Id))[^1];
        Assert.Equal((TaxonomyTermStates.Merged, 2, (Guid?)nordic.Id), (told.State, told.Version, told.MergedIntoId));

        // The internal read says the same, so a consumer whose message was lost is put right when it next starts.
        var read = (await catalog.Taxonomy(taxonomy => taxonomy.AllForServicesAsync(None))).Terms.Single(term => term.TermId == scandinavian.Id);
        Assert.Equal((told.State, told.Version, told.MergedIntoId), (read.State, read.Version, read.MergedIntoId));

        // One action, on the term that went, saying where it went.
        var row = Assert.Single(await catalog.Host.AdminAuditAsync(), entry => entry.Action == AdminAuditActions.TaxonomyTermMerged);
        Assert.Equal(
            (scandinavian.Id, "cuisine/scandinavian", TaxonomyTermStates.Active, "merged:nordic"),
            (row.SubjectId, row.SubjectKey, row.FromState, row.ToState));
    }

    [Fact]
    public async Task What_was_merged_into_a_term_follows_it_when_it_is_merged_in_turn()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var first = await CreatedAsync(catalog, "scandi", "Scandi");
        var second = await CreatedAsync(catalog, "scandinavian", "Scandinavian");
        var third = await CreatedAsync(catalog, "nordic", "Nordic");

        second = Ok(await MergeAsync(catalog, first, second));
        Ok(await MergeAsync(catalog, second, third));

        // One step from anywhere, never a chain, and each term that moved says so.
        Assert.Equal("nordic", (await ReadAsync(catalog, first.Id)).MergedInto!.Key);
        Assert.Equal("nordic", (await ReadAsync(catalog, second.Id)).MergedInto!.Key);
        Assert.Equal(third.Id, (await EventsAsync(catalog, first.Id))[^1].MergedIntoId);
        Assert.Equal([1, 2, 3], (await EventsAsync(catalog, first.Id)).Select(message => message.Version));
    }

    [Fact]
    public async Task A_retired_term_may_be_merged_away_and_a_merged_one_is_never_changed_again()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var nordic = await CreatedAsync(catalog, "nordic", "Nordic");
        var retired = Ok(await RetireAsync(catalog, await CreatedAsync(catalog, "scandinavian", "Scandinavian")));

        nordic = Ok(await MergeAsync(catalog, retired, nordic));
        var merged = await ReadAsync(catalog, retired.Id);
        var before = await WrittenAsync(catalog);

        Refused(await SaveAsync(catalog, merged, "Back again"), CatalogErrorCodes.TermMerged);
        Refused(await ReinstateAsync(catalog, merged), CatalogErrorCodes.TermMerged);
        Refused(await RetireAsync(catalog, merged), CatalogErrorCodes.TermMerged);
        Refused(await MergeAsync(catalog, merged, nordic), CatalogErrorCodes.TermMerged);
        Assert.Equal(before, await WrittenAsync(catalog));
    }

    [Fact]
    public async Task A_merge_into_itself_another_facet_nothing_or_a_term_not_offered_is_refused()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var nordic = await CreatedAsync(catalog, "nordic", "Nordic");
        var weeknight = await CreatedAsync(catalog, "weeknight", "Weeknight", TaxonomyFacets.Occasion);
        var retired = Ok(await RetireAsync(catalog, await CreatedAsync(catalog, "baltic", "Baltic")));
        var before = await WrittenAsync(catalog);

        Refused(await MergeAsync(catalog, nordic, nordic), CatalogErrorCodes.TermMergeInvalid, "intoTermId");
        Refused(await MergeAsync(catalog, nordic, weeknight), CatalogErrorCodes.TermMergeInvalid, "intoTermId");
        Refused(await MergeAsync(catalog, nordic, retired), CatalogErrorCodes.TermMergeInvalid, "intoTermId");
        Refused(await MergeAsync(catalog, nordic, retired with { Id = Guid.CreateVersion7() }), CatalogErrorCodes.TermMergeInvalid, "intoTermId");
        Refused(
            await catalog.Terms(terms => terms.MergeAsync(nordic.Id, new MergeTaxonomyTermViewModel(null, null, null), None)),
            CatalogErrorCodes.TermInvalid,
            "version",
            "intoTermId",
            "intoVersion");

        Assert.Equal(before, await WrittenAsync(catalog));
    }

    [Fact]
    public async Task Two_merges_at_once_cannot_leave_a_term_standing_for_one_that_is_gone()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var first = await CreatedAsync(catalog, "scandi", "Scandi");
        var second = await CreatedAsync(catalog, "scandinavian", "Scandinavian");
        var third = await CreatedAsync(catalog, "nordic", "Nordic");

        // One editor has read both terms and is about to merge the first into the second; another merges the second
        // into the third before that is written. Run at the data layer, past Business's own reading.
        Ok(await MergeAsync(catalog, second, third));
        var late = await catalog.Host.InScopeAsync(provider => provider.GetRequiredService<ITaxonomyAdminDataLayer>().MergeAsync(
            first.Id,
            first.Version,
            second.Id,
            second.Version,
            catalog.Host.Clock.UtcNow,
            new AdminAuditEntryDraft(AdminAuditActions.TaxonomyTermMerged, AdminAuditSubject.Of(first.Id, "cuisine/scandi")),
            None));

        Assert.Equal(TaxonomyWriteStatus.Stale, late.Status);
        Assert.Equal(TaxonomyTermStates.Active, (await ReadAsync(catalog, first.Id)).State);

        // And a merge moves the version of the term it goes into, which is what the other order loses on.
        var target = await ReadAsync(catalog, third.Id);
        Assert.Equal(third.Version + 1, target.Version);
    }

    // ---- The list ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_list_is_narrowed_by_facet_state_and_words_and_says_what_a_merged_term_stands_for()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var nordic = await CreatedAsync(catalog, "nordic", "Nordic", landing: [Words()]);
        var scandinavian = await CreatedAsync(catalog, "scandinavian", "Scandinavian");
        await CreatedAsync(catalog, "wok", "Wok", TaxonomyFacets.Equipment);
        Ok(await RetireAsync(catalog, await CreatedAsync(catalog, "baltic", "Baltic 100%")));
        Ok(await MergeAsync(catalog, scandinavian, nordic));

        Task<AdminTaxonomyTermPageServiceModel> List(string? facet = null, string? state = null, string? words = null) =>
            catalog.Terms(async terms => Ok(await terms.ListAsync(facet, state, words, null, null, None)));

        // Offered ones by default, by facet and then key.
        Assert.Equal(["nordic", "wok"], (await List()).Items.Select(term => term.Key));
        Assert.Equal(["nordic"], (await List(TaxonomyFacets.Cuisine)).Items.Select(term => term.Key));
        Assert.Equal(["baltic", "nordic", "scandinavian", "wok"], (await List(state: "all")).Items.Select(term => term.Key));
        Assert.Equal(["baltic"], (await List(state: TaxonomyTermStates.Retired)).Items.Select(term => term.Key));

        // Any part of a name or a key, in any case; and a percent sign is a percent sign.
        Assert.Equal(["scandinavian"], (await List(state: "all", words: "NAVIAN")).Items.Select(term => term.Key));
        Assert.Equal(["baltic"], (await List(state: "all", words: "%")).Items.Select(term => term.Key));

        var row = Assert.Single((await List()).Items, term => term.Key == "nordic");
        Assert.True(row is { HasHub: true, HasLanding: true, MergedInto: null });
        var gone = Assert.Single((await List(state: TaxonomyTermStates.Merged)).Items);
        Assert.Equal("nordic", gone.MergedInto!.Key);
    }

    [Fact]
    public async Task The_list_pages_across_facets_without_missing_or_repeating_a_term()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        await catalog.ImportStarterTaxonomyAsync();

        var seen = new List<string>();
        string? cursor = null;
        do
        {
            var from = cursor;
            var page = Ok(await catalog.Terms(terms => terms.ListAsync(null, null, null, from, 25, None)));
            Assert.InRange(page.Items.Count, 1, 25);
            seen.AddRange(page.Items.Select(term => $"{term.Facet}/{term.Key}"));
            cursor = page.NextCursor;
        }
        while (cursor is not null);

        Assert.Equal(StarterTaxonomy.Terms.Count, seen.Count);
        Assert.Equal(seen.Count, seen.Distinct().Count());
    }

    [Fact]
    public async Task A_list_asked_for_what_there_is_not_is_refused_on_each_field()
    {
        await using var catalog = await CatalogHost.CreateAsync();

        Refused(
            await catalog.Terms(terms => terms.ListAsync("flavour", "gone", new string('x', 81), "not-a-cursor", 101, None)),
            CatalogErrorCodes.TermInvalid,
            "facet",
            "state",
            "q",
            "cursor",
            "limit");
    }

    // ---- The starter hub copy ------------------------------------------------------------------------------------------

    [Fact]
    public void Every_starter_term_with_a_hub_has_words_written_for_it_and_they_are_valid()
    {
        // The words Search composes are the floor, never the norm (PC-214): a term Catalog ships with is written for.
        Assert.Equal(
            StarterTaxonomy.Terms.Where(term => TaxonomyRules.HasHub(term.Facet)).Select(term => $"{term.Facet}/{term.Key}").Order(StringComparer.Ordinal),
            StarterHubCopy.Entries.Select(hub => $"{hub.Facet}/{hub.Key}").Order(StringComparer.Ordinal));

        Assert.All(StarterHubCopy.Entries, hub => Assert.Null(TaxonomyBusiness.Words(hub).Problem));
    }

    [Fact]
    public async Task The_starter_copy_loads_once_after_the_terms_and_tells_each_hub_it_wrote_for()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        await catalog.ImportStarterTaxonomyAsync();
        var before = (await catalog.Host.OutboxAsync()).Count;

        Assert.True(await catalog.ImportStarterHubCopyAsync());
        Assert.False(await catalog.ImportStarterHubCopyAsync());

        Assert.Equal(StarterHubCopy.Entries.Count, (await catalog.Host.OutboxAsync()).Count - before);

        // A new version, or a consumer that already holds the term would never take the words.
        var italian = await catalog.Host.QueryAsync(context => context.TaxonomyTerms
            .SingleAsync(term => term.Facet == TaxonomyFacets.Cuisine && term.Key == "italian"));
        Assert.Equal(2, italian.Version);
        var told = (await EventsAsync(catalog, italian.Id))[^1];
        Assert.Equal(StarterHubCopy.Entries.Single(hub => hub is { Facet: TaxonomyFacets.Cuisine, Key: "italian" }).Paragraphs, Assert.Single(told.Landing!).Paragraphs);
        Assert.Equal("Italian", Assert.Single(told.Names).Name);
    }

    [Fact]
    public async Task The_starter_copy_leaves_alone_what_an_editor_wrote_and_what_an_editor_merged_away()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        await catalog.ImportStarterTaxonomyAsync();

        async Task<AdminTaxonomyTermServiceModel> Starter(string key)
        {
            var page = Ok(await catalog.Terms(terms => terms.ListAsync(TaxonomyFacets.Cuisine, null, key, null, null, None)));
            return await ReadAsync(catalog, page.Items.Single(term => term.Key == key).Id);
        }

        var written = Ok(await SaveAsync(catalog, await Starter("italian"), "Italian", [Words()]));
        var irish = await Starter("irish");
        Ok(await MergeAsync(catalog, irish, await Starter("british")));

        Assert.True(await catalog.ImportStarterHubCopyAsync());

        Assert.Equal((written.Version, Lede), ((await ReadAsync(catalog, written.Id)).Version, (await ReadAsync(catalog, written.Id)).Landing[0].Lede));
        Assert.Empty((await ReadAsync(catalog, irish.Id)).Landing);
        var import = await catalog.Host.QueryAsync(context => context.StarterImports.SingleAsync(row => row.Version == StarterHubCopy.Version));
        Assert.Equal((StarterHubCopy.Entries.Count - 2, 2), (import.Added, import.Skipped));
    }
}

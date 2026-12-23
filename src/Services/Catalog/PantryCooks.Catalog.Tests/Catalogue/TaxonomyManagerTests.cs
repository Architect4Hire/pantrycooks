using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Domain.Managers.Taxonomy;
using PantryCooks.Catalog.Tests.Support;

namespace PantryCooks.Catalog.Tests.Catalogue;

/// <summary>
/// The taxonomy manager (AD-04, RP.4.5): an editor creates, renames, merges and retires the managed terms, and
/// writes the landing copy of the page that browses each one. A term in use is retired, never deleted.
/// </summary>
public class TaxonomyManagerTests
{
    private const string Cuisine = TaxonomyFacets.Cuisine;

    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task A_new_term_is_active_at_version_one_with_its_event_and_its_audit_row()
    {
        await using var catalog = await CatalogHost.CreateAsync();

        var term = await catalog.CreatedTermAsync(Terms.New(Cuisine, "italian", "Italian"));

        Assert.Equal(TaxonomyTermStates.Active, term.State);
        Assert.Equal(1, term.Version);
        Assert.Null(term.MergedInto);
        Assert.Equal("Italian", Assert.Single(term.Words).Name);

        var published = Assert.Single(await catalog.Host.OutboxAsync());
        var changed = JsonSerializer.Deserialize<TaxonomyTermChangedV1>(published.Body, JsonOptions)!;
        Assert.Equal(term.Id, changed.TermId);
        Assert.Equal(TaxonomyTermStates.Active, changed.State);
        Assert.Null(changed.MergedIntoId);

        var recorded = Assert.Single(await catalog.Host.AdminAuditAsync());
        Assert.Equal(AdminAuditActions.TaxonomyTermCreated, recorded.Action);
        Assert.Equal("cuisine/italian", recorded.SubjectKey);
        Assert.Equal(catalog.EditorAccountId, recorded.ActorAccountId);
    }

    [Fact]
    public async Task A_facet_that_is_not_one_a_malformed_key_or_no_default_locale_words_is_refused()
    {
        await using var catalog = await CatalogHost.CreateAsync();

        var facet = await catalog.TaxonomyAdmin(admin => admin.CreateAsync(Terms.New("flavour", "italian", "Italian"), None));
        Assert.Equal(CatalogErrorCodes.TaxonomyTermInvalid, facet.Error?.Code);
        Assert.Contains("facet", facet.Error!.FieldErrors.Keys);

        var key = await catalog.TaxonomyAdmin(admin => admin.CreateAsync(Terms.New(Cuisine, "Italian Food", "Italian"), None));
        Assert.Contains("key", key.Error!.FieldErrors.Keys);

        var noWords = await catalog.TaxonomyAdmin(admin => admin.CreateAsync(new CreateTaxonomyTermViewModel(Cuisine, "italian", []), None));
        Assert.Contains("words", noWords.Error!.FieldErrors.Keys);

        // Nothing reached the catalogue, and nothing was recorded: a refused change records no admin action.
        Assert.Empty(await catalog.Host.AdminAuditAsync());
        Assert.Empty(await catalog.Host.OutboxAsync());
    }

    [Fact]
    public async Task A_key_its_facet_already_has_is_a_conflict_and_the_same_key_in_another_facet_is_not()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        await catalog.CreatedTermAsync(Terms.New(TaxonomyFacets.Equipment, "grill", "Grill"));

        var again = await catalog.TaxonomyAdmin(admin => admin.CreateAsync(Terms.New(TaxonomyFacets.Equipment, "grill", "Griddle"), None));
        Assert.Equal(CatalogErrorCodes.TaxonomyTermKeyTaken, again.Error?.Code);

        // A key may repeat across facets: "grill" the equipment and "grill" the technique are two labels.
        var technique = await catalog.TaxonomyAdmin(admin => admin.CreateAsync(Terms.New(TaxonomyFacets.Technique, "grill", "Grilling"), None));
        Assert.True(technique.Succeeded, CatalogHost.Explain(technique.Error));
    }

    [Fact]
    public async Task A_rename_changes_the_words_and_the_copy_and_never_the_key()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var term = await catalog.CreatedTermAsync(Terms.New(Cuisine, "middle-eastern", "Mideast"));

        var renamed = await catalog.TaxonomyAdmin(admin => admin.SaveAsync(
            term.Id,
            Terms.Save(term, save => save with
            {
                Words = [Terms.Words("Middle Eastern", "Flatbreads, pulses, grilled meat and herbs by the bunch.", ["Lemon, garlic and sumac are what make it taste bright."])],
            }),
            None));

        Assert.True(renamed.Succeeded, CatalogHost.Explain(renamed.Error));
        var words = Assert.Single(renamed.Value!.Words);
        Assert.Equal("Middle Eastern", words.Name);
        Assert.Equal("Flatbreads, pulses, grilled meat and herbs by the bunch.", words.Lede);
        Assert.Equal("Lemon, garlic and sumac are what make it taste bright.", Assert.Single(words.Paragraphs));

        // The address is the key, and a rename never moves it.
        Assert.Equal("middle-eastern", renamed.Value!.Key);
        Assert.Equal(Cuisine, renamed.Value!.Facet);
        Assert.Equal(2, renamed.Value!.Version);

        // The copy travels with the term, so a consumer's page reads an editor's words from the one event.
        var last = (await catalog.Host.OutboxAsync())[^1];
        var changed = JsonSerializer.Deserialize<TaxonomyTermChangedV1>(last.Body, JsonOptions)!;
        var name = Assert.Single(changed.Names);
        Assert.Equal("Middle Eastern", name.Name);
        Assert.Equal("Lemon, garlic and sumac are what make it taste bright.", Assert.Single(name.Paragraphs!));
    }

    [Fact]
    public async Task A_save_from_an_older_version_is_refused_and_writes_nothing()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var term = await catalog.CreatedTermAsync(Terms.New(Cuisine, "italian", "Italian"));

        var first = await catalog.TaxonomyAdmin(admin => admin.SaveAsync(term.Id, Terms.Save(term, save => save with { Words = [Terms.Words("Italiano")] }), None));
        Assert.True(first.Succeeded, CatalogHost.Explain(first.Error));

        var stale = await catalog.TaxonomyAdmin(admin => admin.SaveAsync(term.Id, Terms.Save(term, save => save with { Words = [Terms.Words("Italienne")] }), None));
        Assert.Equal(CatalogErrorCodes.TaxonomyTermStale, stale.Error?.Code);

        var current = await catalog.TaxonomyAdmin(admin => admin.GetAsync(term.Id, None));
        Assert.Equal("Italiano", Assert.Single(current.Value!.Words).Name);
    }

    [Fact]
    public async Task Blank_paragraphs_are_no_copy_rather_than_empty_paragraphs()
    {
        await using var catalog = await CatalogHost.CreateAsync();

        var term = await catalog.CreatedTermAsync(Terms.New(Cuisine, "italian", "Italian", lede: " ", paragraphs: ["", "   ", null]));

        var words = Assert.Single(term.Words);
        Assert.Null(words.Lede);
        Assert.Empty(words.Paragraphs);

        // Null in the column and null on the wire: a consumer reads "nobody has written any", never an empty list.
        var stored = await catalog.Host.QueryAsync(context => context.TaxonomyTerms
            .Include(each => each.Names)
            .SingleAsync(each => each.Id == term.Id));
        Assert.Null(Assert.Single(stored.Names).Paragraphs);

        var changed = JsonSerializer.Deserialize<TaxonomyTermChangedV1>(Assert.Single(await catalog.Host.OutboxAsync()).Body, JsonOptions)!;
        Assert.Null(Assert.Single(changed.Names).Paragraphs);
    }

    [Fact]
    public async Task Copy_longer_than_the_reference_read_publishes_is_refused()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var limits = (await catalog.TaxonomyAdmin(admin => Task.FromResult(admin.Reference()))).Limits;

        var longLede = await catalog.TaxonomyAdmin(admin => admin.CreateAsync(
            Terms.New(Cuisine, "italian", "Italian", lede: new string('x', limits.LedeMaxLength + 1)), None));
        Assert.Contains("words[0].lede", longLede.Error!.FieldErrors.Keys);

        var manyParagraphs = await catalog.TaxonomyAdmin(admin => admin.CreateAsync(
            Terms.New(Cuisine, "italian", "Italian", paragraphs: [.. Enumerable.Range(0, limits.MaxParagraphs + 1).Select(index => $"Paragraph {index}.")]),
            None));
        Assert.Contains("words[0].paragraphs", manyParagraphs.Error!.FieldErrors.Keys);

        var longParagraph = await catalog.TaxonomyAdmin(admin => admin.CreateAsync(
            Terms.New(Cuisine, "italian", "Italian", paragraphs: [new string('x', limits.ParagraphMaxLength + 1)]), None));
        Assert.Contains("words[0].paragraphs", longParagraph.Error!.FieldErrors.Keys);
    }

    [Fact]
    public async Task Copy_may_be_written_for_a_term_in_any_facet()
    {
        await using var catalog = await CatalogHost.CreateAsync();

        // Catalog knows nothing of hubs: which facets have a page that draws the copy is Search's own closed list,
        // so a technique may carry copy and nothing shows it until something browses techniques.
        var technique = await catalog.CreatedTermAsync(
            Terms.New(TaxonomyFacets.Technique, "braising", "Braising", lede: "Brown it, then let it go quietly for an hour."));

        Assert.Equal("Brown it, then let it go quietly for an hour.", Assert.Single(technique.Words).Lede);
    }

    [Fact]
    public async Task A_retired_term_is_not_offered_and_can_be_reinstated()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var term = await catalog.CreatedTermAsync(Terms.New(Cuisine, "italian", "Italian"));

        var retired = await catalog.TaxonomyAdmin(admin => admin.RetireAsync(term.Id, new TaxonomyTermStateViewModel(term.Version), None));
        Assert.True(retired.Succeeded, CatalogHost.Explain(retired.Error));
        Assert.Equal(TaxonomyTermStates.Retired, retired.Value!.State);

        var offered = await catalog.Taxonomy(taxonomy => taxonomy.OfferedAsync(Cuisine, CatalogHost.Locale, None));
        Assert.Empty(Assert.Single(offered.Value!.Facets).Terms);

        var back = await catalog.TaxonomyAdmin(admin => admin.ReinstateAsync(term.Id, new TaxonomyTermStateViewModel(retired.Value!.Version), None));
        Assert.Equal(TaxonomyTermStates.Active, back.Value!.State);

        var again = await catalog.Taxonomy(taxonomy => taxonomy.OfferedAsync(Cuisine, CatalogHost.Locale, None));
        Assert.Single(Assert.Single(again.Value!.Facets).Terms);

        var actions = (await catalog.Host.AdminAuditAsync()).Select(row => row.Action).ToList();
        Assert.Contains(AdminAuditActions.TaxonomyTermRetired, actions);
        Assert.Contains(AdminAuditActions.TaxonomyTermReinstated, actions);
    }

    [Fact]
    public async Task Retiring_a_term_that_is_already_retired_changes_nothing_and_publishes_nothing()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var term = await catalog.CreatedTermAsync(Terms.New(Cuisine, "italian", "Italian"));
        var retired = await catalog.TaxonomyAdmin(admin => admin.RetireAsync(term.Id, new TaxonomyTermStateViewModel(term.Version), None));

        var before = (await catalog.Host.OutboxAsync()).Count;
        var again = await catalog.TaxonomyAdmin(admin => admin.RetireAsync(term.Id, new TaxonomyTermStateViewModel(retired.Value!.Version), None));

        Assert.True(again.Succeeded, CatalogHost.Explain(again.Error));
        Assert.Equal(retired.Value!.Version, again.Value!.Version);
        Assert.Equal(before, (await catalog.Host.OutboxAsync()).Count);
    }

    [Fact]
    public void There_is_no_way_to_delete_a_term()
    {
        // A term in use is retired or merged (AD-04): Catalog cannot see which recipes point at one, so the only
        // ways out of `active` are the two that keep the row. Held to the controller's own route table.
        var routes = typeof(PantryCooks.Catalog.Api.Controllers.CatalogTaxonomyAdminController)
            .GetMethods()
            .SelectMany(method => method.GetCustomAttributes(inherit: false))
            .Select(attribute => attribute.GetType().Name)
            .ToList();

        Assert.DoesNotContain("HttpDeleteAttribute", routes);
    }

    [Fact]
    public async Task A_merge_points_the_term_at_its_survivor_and_publishes_both()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var survivor = await catalog.CreatedTermAsync(Terms.New(Cuisine, "italian", "Italian"));
        var duplicate = await catalog.CreatedTermAsync(Terms.New(Cuisine, "italiano", "Italiano"));
        var beforeMerge = (await catalog.Host.OutboxAsync()).Count;

        var merged = await catalog.TaxonomyAdmin(admin => admin.MergeAsync(
            duplicate.Id, new MergeTaxonomyTermViewModel(duplicate.Version, survivor.Id, survivor.Version), None));

        Assert.True(merged.Succeeded, CatalogHost.Explain(merged.Error));
        Assert.Equal(TaxonomyTermStates.Merged, merged.Value!.State);
        Assert.Equal(survivor.Id, merged.Value!.MergedInto?.Id);
        Assert.Equal("italian", merged.Value!.MergedInto?.Key);

        // Both terms are published: the one that went, so every consumer rewrites its own references, and the
        // survivor, whose library has changed even though its words have not.
        var events = (await catalog.Host.OutboxAsync())
            .Skip(beforeMerge)
            .Select(row => JsonSerializer.Deserialize<TaxonomyTermChangedV1>(row.Body, JsonOptions)!)
            .ToList();

        Assert.Equal(2, events.Count);
        var gone = Assert.Single(events, each => each.TermId == duplicate.Id);
        Assert.Equal(TaxonomyTermStates.Merged, gone.State);
        Assert.Equal(survivor.Id, gone.MergedIntoId);

        var kept = Assert.Single(events, each => each.TermId == survivor.Id);
        Assert.Equal(TaxonomyTermStates.Active, kept.State);
        Assert.Null(kept.MergedIntoId);

        var recorded = Assert.Single(await catalog.Host.AdminAuditAsync(), row => row.Action == AdminAuditActions.TaxonomyTermMerged);
        Assert.Equal("cuisine/italiano", recorded.SubjectKey);
        Assert.Equal("merged:italian", recorded.ToState);
    }

    [Fact]
    public async Task A_merged_term_is_offered_nowhere_and_is_never_changed_again()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var survivor = await catalog.CreatedTermAsync(Terms.New(Cuisine, "italian", "Italian"));
        var duplicate = await catalog.CreatedTermAsync(Terms.New(Cuisine, "italiano", "Italiano"));
        var merged = await catalog.TaxonomyAdmin(admin => admin.MergeAsync(
            duplicate.Id, new MergeTaxonomyTermViewModel(duplicate.Version, survivor.Id, survivor.Version), None));

        var offered = await catalog.Taxonomy(taxonomy => taxonomy.OfferedAsync(Cuisine, CatalogHost.Locale, None));
        Assert.Equal("italian", Assert.Single(Assert.Single(offered.Value!.Facets).Terms).Key);

        var saved = await catalog.TaxonomyAdmin(admin => admin.SaveAsync(
            duplicate.Id, new SaveTaxonomyTermViewModel(merged.Value!.Version, [Terms.Words("Italiano")]), None));
        Assert.Equal(CatalogErrorCodes.TaxonomyTermMerged, saved.Error?.Code);

        var retired = await catalog.TaxonomyAdmin(admin => admin.RetireAsync(
            duplicate.Id, new TaxonomyTermStateViewModel(merged.Value!.Version), None));
        Assert.Equal(CatalogErrorCodes.TaxonomyTermMerged, retired.Error?.Code);

        // And there is no unmerge: a second merge of the same term is refused too.
        var again = await catalog.TaxonomyAdmin(admin => admin.MergeAsync(
            duplicate.Id, new MergeTaxonomyTermViewModel(merged.Value!.Version, survivor.Id, survivor.Version + 1), None));
        Assert.Equal(CatalogErrorCodes.TaxonomyTermMerged, again.Error?.Code);
    }

    [Fact]
    public async Task A_merge_into_itself_another_facet_a_retired_term_or_nothing_is_refused()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var cuisine = await catalog.CreatedTermAsync(Terms.New(Cuisine, "italian", "Italian"));
        var technique = await catalog.CreatedTermAsync(Terms.New(TaxonomyFacets.Technique, "braising", "Braising"));
        var retiredTerm = await catalog.CreatedTermAsync(Terms.New(Cuisine, "italiano", "Italiano"));
        var retired = await catalog.TaxonomyAdmin(admin => admin.RetireAsync(retiredTerm.Id, new TaxonomyTermStateViewModel(retiredTerm.Version), None));

        var itself = await catalog.TaxonomyAdmin(admin => admin.MergeAsync(
            cuisine.Id, new MergeTaxonomyTermViewModel(cuisine.Version, cuisine.Id, cuisine.Version), None));
        Assert.Equal(CatalogErrorCodes.TaxonomyMergeInvalid, itself.Error?.Code);

        var acrossFacets = await catalog.TaxonomyAdmin(admin => admin.MergeAsync(
            cuisine.Id, new MergeTaxonomyTermViewModel(cuisine.Version, technique.Id, technique.Version), None));
        Assert.Equal(CatalogErrorCodes.TaxonomyMergeInvalid, acrossFacets.Error?.Code);

        var intoRetired = await catalog.TaxonomyAdmin(admin => admin.MergeAsync(
            cuisine.Id, new MergeTaxonomyTermViewModel(cuisine.Version, retiredTerm.Id, retired.Value!.Version), None));
        Assert.Equal(CatalogErrorCodes.TaxonomyMergeInvalid, intoRetired.Error?.Code);

        var intoNothing = await catalog.TaxonomyAdmin(admin => admin.MergeAsync(
            cuisine.Id, new MergeTaxonomyTermViewModel(cuisine.Version, Guid.CreateVersion7(), 1), None));
        Assert.Equal(CatalogErrorCodes.TaxonomyMergeInvalid, intoNothing.Error?.Code);

        // Every one of them refused, and the term is untouched.
        var current = await catalog.TaxonomyAdmin(admin => admin.GetAsync(cuisine.Id, None));
        Assert.Equal(TaxonomyTermStates.Active, current.Value!.State);
        Assert.Equal(cuisine.Version, current.Value!.Version);
    }

    [Fact]
    public async Task A_merge_from_an_older_version_of_either_term_is_refused()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var survivor = await catalog.CreatedTermAsync(Terms.New(Cuisine, "italian", "Italian"));
        var duplicate = await catalog.CreatedTermAsync(Terms.New(Cuisine, "italiano", "Italiano"));

        // Somebody renamed the survivor since the editor opened the merge.
        await catalog.TaxonomyAdmin(admin => admin.SaveAsync(survivor.Id, Terms.Save(survivor, save => save with { Words = [Terms.Words("Italian food")] }), None));

        var stale = await catalog.TaxonomyAdmin(admin => admin.MergeAsync(
            duplicate.Id, new MergeTaxonomyTermViewModel(duplicate.Version, survivor.Id, survivor.Version), None));
        Assert.Equal(CatalogErrorCodes.TaxonomyTermStale, stale.Error?.Code);

        var current = await catalog.TaxonomyAdmin(admin => admin.GetAsync(duplicate.Id, None));
        Assert.Equal(TaxonomyTermStates.Active, current.Value!.State);
    }

    [Fact]
    public async Task The_editors_list_filters_by_facet_state_and_word_and_pages_by_facet_then_key()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var italian = await catalog.CreatedTermAsync(Terms.New(Cuisine, "italian", "Italian"));
        await catalog.CreatedTermAsync(Terms.New(Cuisine, "japanese", "Japanese"));
        await catalog.CreatedTermAsync(Terms.New(TaxonomyFacets.Course, "dessert", "Dessert"));
        await catalog.TaxonomyAdmin(admin => admin.RetireAsync(italian.Id, new TaxonomyTermStateViewModel(italian.Version), None));

        var active = await catalog.TaxonomyAdmin(admin => admin.ListAsync(null, null, null, null, null, None));
        Assert.Equal(["course/dessert", "cuisine/japanese"], Keys(active.Value!));

        var retired = await catalog.TaxonomyAdmin(admin => admin.ListAsync(null, TaxonomyTermStates.Retired, null, null, null, None));
        Assert.Equal(["cuisine/italian"], Keys(retired.Value!));

        var all = await catalog.TaxonomyAdmin(admin => admin.ListAsync(Cuisine, "all", null, null, null, None));
        Assert.Equal(["cuisine/italian", "cuisine/japanese"], Keys(all.Value!));

        // A word matches a key or any locale's name.
        var byName = await catalog.TaxonomyAdmin(admin => admin.ListAsync(null, "all", "Japan", null, null, None));
        Assert.Equal(["cuisine/japanese"], Keys(byName.Value!));

        // And the page's cursor carries on from where it ended, in facet-then-key order.
        var first = await catalog.TaxonomyAdmin(admin => admin.ListAsync(null, "all", null, null, 1, None));
        Assert.Equal(["course/dessert"], Keys(first.Value!));
        Assert.NotNull(first.Value!.NextCursor);

        var next = await catalog.TaxonomyAdmin(admin => admin.ListAsync(null, "all", null, first.Value!.NextCursor, 2, None));
        Assert.Equal(["cuisine/italian", "cuisine/japanese"], Keys(next.Value!));
        Assert.Null(next.Value!.NextCursor);
    }

    [Fact]
    public async Task The_list_says_which_terms_have_landing_copy()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        await catalog.CreatedTermAsync(Terms.New(Cuisine, "italian", "Italian", lede: "Pasta, risotto and slow ragus."));
        await catalog.CreatedTermAsync(Terms.New(Cuisine, "japanese", "Japanese"));

        var listed = await catalog.TaxonomyAdmin(admin => admin.ListAsync(Cuisine, null, null, null, null, None));

        Assert.True(Assert.Single(listed.Value!.Items, row => row.Key == "italian").HasCopy);
        Assert.False(Assert.Single(listed.Value!.Items, row => row.Key == "japanese").HasCopy);
    }

    [Fact]
    public async Task A_cursor_that_is_not_one_and_a_state_that_is_not_one_are_refused()
    {
        await using var catalog = await CatalogHost.CreateAsync();

        var cursor = await catalog.TaxonomyAdmin(admin => admin.ListAsync(null, null, null, "not-a-cursor", null, None));
        Assert.Contains("cursor", cursor.Error!.FieldErrors.Keys);

        var state = await catalog.TaxonomyAdmin(admin => admin.ListAsync(null, "deleted", null, null, null, None));
        Assert.Contains("state", state.Error!.FieldErrors.Keys);

        var limit = await catalog.TaxonomyAdmin(admin => admin.ListAsync(null, null, null, null, 0, None));
        Assert.Contains("limit", limit.Error!.FieldErrors.Keys);
    }

    [Fact]
    public async Task A_term_that_does_not_exist_answers_the_same_for_every_operation()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var nobody = Guid.CreateVersion7();

        Assert.Equal(CatalogErrorCodes.TaxonomyTermNotFound, (await catalog.TaxonomyAdmin(admin => admin.GetAsync(nobody, None))).Error?.Code);
        Assert.Equal(
            CatalogErrorCodes.TaxonomyTermNotFound,
            (await catalog.TaxonomyAdmin(admin => admin.SaveAsync(nobody, new SaveTaxonomyTermViewModel(1, [Terms.Words("Italian")]), None))).Error?.Code);
        Assert.Equal(
            CatalogErrorCodes.TaxonomyTermNotFound,
            (await catalog.TaxonomyAdmin(admin => admin.RetireAsync(nobody, new TaxonomyTermStateViewModel(1), None))).Error?.Code);
        Assert.Equal(
            CatalogErrorCodes.TaxonomyTermNotFound,
            (await catalog.TaxonomyAdmin(admin => admin.MergeAsync(nobody, new MergeTaxonomyTermViewModel(1, Guid.CreateVersion7(), 1), None))).Error?.Code);
    }

    [Fact]
    public async Task The_internal_read_carries_a_merged_terms_survivor_and_every_locales_copy()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var survivor = await catalog.CreatedTermAsync(Terms.New(Cuisine, "italian", "Italian", lede: "Pasta, risotto and slow ragus."));
        var duplicate = await catalog.CreatedTermAsync(Terms.New(Cuisine, "italiano", "Italiano"));
        await catalog.TaxonomyAdmin(admin => admin.MergeAsync(
            duplicate.Id, new MergeTaxonomyTermViewModel(duplicate.Version, survivor.Id, survivor.Version), None));

        var terms = await catalog.Taxonomy(taxonomy => taxonomy.AllForServicesAsync(None));

        var gone = Assert.Single(terms.Terms, term => term.TermId == duplicate.Id);
        Assert.Equal(TaxonomyTermStates.Merged, gone.State);
        Assert.Equal(survivor.Id, gone.MergedIntoId);

        // The backfill and the event are read by one rule, so the copy has to travel on both (PC-130).
        var kept = Assert.Single(terms.Terms, term => term.TermId == survivor.Id);
        Assert.Equal("Pasta, risotto and slow ragus.", Assert.Single(kept.Names).Lede);
    }

    [Fact]
    public async Task The_starter_taxonomy_leaves_an_editors_term_alone()
    {
        await using var catalog = await CatalogHost.CreateAsync();

        // The editor got there first with this key: theirs stands, and the loader says nothing about it twice.
        await catalog.CreatedTermAsync(Terms.New(Cuisine, "italian", "Italian cooking"));
        Assert.True(await catalog.ImportStarterTaxonomyAsync());

        var listed = await catalog.TaxonomyAdmin(admin => admin.ListAsync(Cuisine, null, "italian", null, null, None));
        var term = Assert.Single(listed.Value!.Items, row => row.Key == "italian");
        Assert.Equal("Italian cooking", term.Name);
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static IReadOnlyList<string> Keys(AdminTaxonomyTermPageServiceModel page) =>
        [.. page.Items.Select(row => $"{row.Facet}/{row.Key}")];
}

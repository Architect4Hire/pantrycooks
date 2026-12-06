using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Catalog.Domain;
using PantryCooks.Catalog.Domain.Business;
using PantryCooks.Catalog.Domain.Data;
using PantryCooks.Catalog.Domain.Managers.Taxonomy;
using PantryCooks.Catalog.Tests.Support;

namespace PantryCooks.Catalog.Tests.Catalogue;

/// <summary>
/// The managed taxonomy (RP.1.6, RC-06): the starter terms, the event each one is born with, the public read an
/// editor picks from and the internal read another service's projection is filled from.
/// </summary>
public class TaxonomyTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public void The_starter_taxonomy_is_valid_and_covers_every_facet()
    {
        Assert.All(StarterTaxonomy.Terms, term => Assert.Null(TaxonomyBusiness.Problem(term)));

        // A key is unique within its facet, which the database would refuse anyway; caught here, before a deploy.
        Assert.Equal(
            StarterTaxonomy.Terms.Count,
            StarterTaxonomy.Terms.Select(term => (term.Facet, term.Key)).Distinct().Count());

        foreach (var facet in TaxonomyFacets.All)
        {
            Assert.Contains(StarterTaxonomy.Terms, term => term.Facet == facet);
        }

        Assert.Equal(112, StarterTaxonomy.Terms.Count);
    }

    [Theory]
    [InlineData("flavour", "italian", "Italian")]
    [InlineData("cuisine", "Italian", "Italian")]
    [InlineData("cuisine", "italian food", "Italian")]
    [InlineData("cuisine", "italian", " ")]
    public void A_term_with_a_facet_not_on_the_list_a_key_that_is_not_one_or_no_name_is_refused(
        string facet, string key, string name) =>
        Assert.NotNull(TaxonomyBusiness.Problem(new StarterTerm(facet, key, name)));

    [Fact]
    public async Task The_starter_taxonomy_loads_once_and_each_term_is_born_with_its_event()
    {
        await using var catalog = await CatalogHost.CreateAsync();

        Assert.True(await catalog.ImportStarterTaxonomyAsync());
        Assert.False(await catalog.ImportStarterTaxonomyAsync());

        var terms = await catalog.Host.QueryAsync(context => context.TaxonomyTerms.Include(term => term.Names).ToListAsync());
        Assert.Equal(StarterTaxonomy.Terms.Count, terms.Count);
        Assert.All(terms, term =>
        {
            Assert.Equal(TaxonomyTermStates.Active, term.State);
            Assert.Equal(1, term.Version);
            Assert.Equal(CatalogHost.Locale, Assert.Single(term.Names).Locale);
        });

        // One event per term, written with it, and none for the second load, which wrote nothing.
        var outbox = await catalog.Host.OutboxAsync();
        Assert.Equal(terms.Count, outbox.Count);
        Assert.All(outbox, row =>
        {
            Assert.Equal("Catalog.TaxonomyTermChanged.v1", row.EventType);
            Assert.Equal("catalog-events", row.Destination);
            Assert.Null(row.AccountId);
            Assert.Null(row.HouseholdId);
        });

        var italian = terms.Single(term => term is { Facet: TaxonomyFacets.Cuisine, Key: "italian" });
        var published = outbox
            .Select(row => JsonSerializer.Deserialize<TaxonomyTermChangedV1>(row.Body, MessageEnvelope.JsonOptions)!)
            .Single(message => message.TermId == italian.Id);

        Assert.Equal(TaxonomyFacets.Cuisine, published.Facet);
        Assert.Equal("italian", published.Key);
        Assert.Equal(TaxonomyTermStates.Active, published.State);
        Assert.Equal(1, published.Version);
        Assert.Equal(new TaxonomyTermNameV1(CatalogHost.Locale, "Italian"), Assert.Single(published.Names));

        // And the dispatcher sends them to Catalog's topic, a batch at a time, until none is left.
        while ((await catalog.Host.DispatchAsync()).Sent > 0)
        {
        }

        Assert.Equal(terms.Count, catalog.Host.Published.Count(message => message.Destination == "catalog-events"));
    }

    [Fact]
    public async Task A_starter_term_whose_key_an_editor_already_used_is_left_alone_and_says_nothing()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var editors = Guid.CreateVersion7();

        // What RP.4.5's create will write: the editor's own Italian, renamed, before the starter list arrives.
        await catalog.Host.InScopeAsync(async provider =>
        {
            var context = provider.GetRequiredService<CatalogDbContext>();
            context.TaxonomyTerms.Add(new TaxonomyTerm
            {
                Id = editors,
                Facet = TaxonomyFacets.Cuisine,
                Key = "italian",
                State = TaxonomyTermStates.Active,
                Version = 4,
                CreatedAt = catalog.Host.Clock.UtcNow,
                UpdatedAt = catalog.Host.Clock.UtcNow,
                Names = { new TaxonomyTermName { TermId = editors, Locale = CatalogHost.Locale, Name = "Italian (regional)" } },
            });
            await context.SaveChangesAsync();
        });

        Assert.True(await catalog.ImportStarterTaxonomyAsync());

        var italian = await catalog.Host.QueryAsync(context => context.TaxonomyTerms.Include(term => term.Names)
            .SingleAsync(term => term.Facet == TaxonomyFacets.Cuisine && term.Key == "italian"));
        Assert.Equal(editors, italian.Id);
        Assert.Equal(4, italian.Version);
        Assert.Equal("Italian (regional)", Assert.Single(italian.Names).Name);

        var outbox = await catalog.Host.OutboxAsync();
        Assert.Equal(StarterTaxonomy.Terms.Count - 1, outbox.Count);
        Assert.DoesNotContain(outbox, row => row.Body.Contains(editors.ToString(), StringComparison.OrdinalIgnoreCase));

        var import = await catalog.Host.QueryAsync(context => context.StarterImports.SingleAsync(row => row.Version == StarterTaxonomy.Version));
        Assert.Equal(StarterTaxonomy.Terms.Count - 1, import.Added);
        Assert.Equal(1, import.Skipped);
    }

    [Fact]
    public async Task A_load_that_fails_writes_no_term_no_event_and_no_record_that_it_ran()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        var taken = Guid.CreateVersion7();

        await catalog.Host.InScopeAsync(async provider =>
        {
            var context = provider.GetRequiredService<CatalogDbContext>();
            context.TaxonomyTerms.Add(new TaxonomyTerm
            {
                Id = taken,
                Facet = TaxonomyFacets.Season,
                Key = "monsoon",
                State = TaxonomyTermStates.Active,
                Version = 1,
                CreatedAt = catalog.Host.Clock.UtcNow,
                UpdatedAt = catalog.Host.Clock.UtcNow,
            });
            await context.SaveChangesAsync();
        });

        // The second draft reuses an id that is already a term's, so the one save that would write both terms and
        // both events fails as a whole: the event goes with its term or not at all.
        IReadOnlyList<TaxonomyTermDraft> drafts =
        [
            new(Guid.CreateVersion7(), TaxonomyFacets.Season, "spring", [new TaxonomyNameRecord(CatalogHost.Locale, "Spring")]),
            new(taken, TaxonomyFacets.Season, "summer", [new TaxonomyNameRecord(CatalogHost.Locale, "Summer")]),
        ];

        await Assert.ThrowsAsync<DbUpdateException>(() => catalog.Host.InScopeAsync(provider =>
            provider.GetRequiredService<ITaxonomyDataLayer>().ImportStarterAsync("taxonomy-test", drafts, catalog.Host.Clock.UtcNow, None)));

        Assert.Empty(await catalog.Host.OutboxAsync());
        Assert.Equal(1, await catalog.Host.QueryAsync(context => context.TaxonomyTerms.CountAsync()));
        Assert.False(await catalog.Host.QueryAsync(context => context.TaxonomyTerms.AnyAsync(term => term.Key == "spring")));
        Assert.False(await catalog.Host.QueryAsync(context => context.StarterImports.AnyAsync(row => row.Version == "taxonomy-test")));
    }

    [Fact]
    public async Task The_public_read_offers_every_facet_in_order_by_name_and_leaves_a_retired_term_out()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        await catalog.ImportStarterTaxonomyAsync();
        await RetireAsync(catalog, TaxonomyFacets.Cuisine, "irish");

        var read = await catalog.Taxonomy(taxonomy => taxonomy.OfferedAsync(null, null, None));

        Assert.True(read.Succeeded, read.Error?.Code);
        Assert.Equal(CatalogHost.Locale, read.Value!.Locale);
        Assert.Equal(TaxonomyFacets.All, read.Value.Facets.Select(facet => facet.Facet));

        var cuisines = read.Value.Facets[0].Terms;
        Assert.Equal(23, cuisines.Count);
        Assert.DoesNotContain(cuisines, term => term.Key == "irish");
        Assert.Equal(cuisines.OrderBy(term => term.Name, StringComparer.OrdinalIgnoreCase).Select(term => term.Key), cuisines.Select(term => term.Key));
        Assert.Contains(new TaxonomyTermServiceModel("middle-eastern", "Middle Eastern"), cuisines);

        var seasons = read.Value.Facets.Single(facet => facet.Facet == TaxonomyFacets.Season).Terms;
        Assert.Equal(["fall", "spring", "summer", "winter"], seasons.Select(term => term.Key));
    }

    [Fact]
    public async Task The_public_read_answers_one_facet_when_asked_and_refuses_one_there_is_not()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        await catalog.ImportStarterTaxonomyAsync();

        var equipment = await catalog.Taxonomy(taxonomy => taxonomy.OfferedAsync(TaxonomyFacets.Equipment, "en-us", None));
        Assert.True(equipment.Succeeded, equipment.Error?.Code);
        Assert.Equal(TaxonomyFacets.Equipment, Assert.Single(equipment.Value!.Facets).Facet);
        Assert.Equal(16, equipment.Value.Facets[0].Terms.Count);

        var refused = await catalog.Taxonomy(taxonomy => taxonomy.OfferedAsync("flavour", "fr-FR", None));
        Assert.False(refused.Succeeded);
        Assert.Equal(Domain.Managers.Ingredients.CatalogErrorCodes.LookupInvalid, refused.Error!.Code);
        Assert.Equal(["facet", "locale"], refused.Error.FieldErrors.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task An_empty_catalogue_offers_every_facet_with_no_terms()
    {
        await using var catalog = await CatalogHost.CreateAsync();

        var read = await catalog.Taxonomy(taxonomy => taxonomy.OfferedAsync(null, null, None));

        Assert.Equal(TaxonomyFacets.All.Count, read.Value!.Facets.Count);
        Assert.All(read.Value.Facets, facet => Assert.Empty(facet.Terms));
    }

    [Fact]
    public async Task The_internal_read_answers_every_term_in_every_state_with_its_version_and_names()
    {
        await using var catalog = await CatalogHost.CreateAsync();
        await catalog.ImportStarterTaxonomyAsync();
        await RetireAsync(catalog, TaxonomyFacets.Cuisine, "irish");

        var all = await catalog.Taxonomy(taxonomy => taxonomy.AllForServicesAsync(None));

        Assert.Equal(StarterTaxonomy.Terms.Count, all.Terms.Count);

        var irish = all.Terms.Single(term => term is { Facet: TaxonomyFacets.Cuisine, Key: "irish" });
        Assert.Equal(TaxonomyTermStates.Retired, irish.State);
        Assert.Equal(2, irish.Version);
        Assert.Equal(new TaxonomyTermNameV1(CatalogHost.Locale, "Irish"), Assert.Single(irish.Names));

        // Ordered by facet and key, so two reads are comparable line by line.
        Assert.Equal(
            all.Terms.OrderBy(term => term.Facet, StringComparer.Ordinal).ThenBy(term => term.Key, StringComparer.Ordinal).Select(term => term.TermId),
            all.Terms.Select(term => term.TermId));
    }

    /// <summary>What RP.4.5's retire will do to a term; written straight to the row until then.</summary>
    private static Task RetireAsync(CatalogHost catalog, string facet, string key) => catalog.Host.InScopeAsync(async provider =>
    {
        var context = provider.GetRequiredService<CatalogDbContext>();
        var term = await context.TaxonomyTerms.SingleAsync(row => row.Facet == facet && row.Key == key);
        term.State = TaxonomyTermStates.Retired;
        term.Version++;
        await context.SaveChangesAsync();
    });
}

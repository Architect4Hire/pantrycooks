using PantryCooks.Catalog.Contracts;
using PantryCooks.Recipes.Domain.Gateways.Catalog;
using PantryCooks.Recipes.Domain.Managers.Taxonomy;

namespace PantryCooks.Recipes.Tests.Support;

/// <summary>
/// Catalog's internal taxonomy read, as the backfill sees it through its Gateway: the terms it answers, or the
/// failure it answers with, and how often it was asked.
/// </summary>
public sealed class FakeCatalogTaxonomy : ICatalogTaxonomyGateway
{
    private readonly List<TaxonomyTermChangedV1> terms = [];

    /// <summary>When set, the read throws it, as an unreachable Catalog does.</summary>
    public Exception? Failure { get; set; }

    public int Calls { get; private set; }

    /// <summary>Catalog holds <paramref name="term"/>, replacing any copy of it it held.</summary>
    public void Holds(TaxonomyTermChangedV1 term)
    {
        terms.RemoveAll(held => held.TermId == term.TermId);
        terms.Add(term);
    }

    Task<IReadOnlyList<TermUpdate>> ICatalogTaxonomyGateway.ListTermsAsync(CancellationToken cancellationToken)
    {
        Calls++;
        if (Failure is { } failure)
        {
            throw failure;
        }

        return Task.FromResult<IReadOnlyList<TermUpdate>>(
        [
            .. terms.Select(term => new TermUpdate(
                term.TermId,
                term.Facet,
                term.Key,
                term.State,
                term.Version,
                [.. term.Names.Select(name => new TermNameUpdate(name.Locale, name.Name))],
                TermUpdate.SurvivorOf(term.State, term.MergedIntoId))),
        ]);
    }
}

/// <summary>Taxonomy terms as Catalog would publish them.</summary>
public static class TestTerms
{
    /// <summary>One term at <paramref name="version"/>, named in the default locale.</summary>
    public static TaxonomyTermChangedV1 Term(
        string facet,
        string key,
        string? name = null,
        string state = TaxonomyTermStates.Active,
        int version = 1,
        Guid? id = null) =>
        new(id ?? Guid.CreateVersion7(), facet, key, state, version, [new TaxonomyTermNameV1(TaxonomyLocales.Default, name ?? Named(key))]);

    /// <summary>"middle-eastern" as "Middle eastern": a name a test can predict from the key.</summary>
    public static string Named(string key) => char.ToUpperInvariant(key[0]) + key[1..].Replace('-', ' ');

    /// <summary>A few terms of every facet, enough for a recipe to be described by.</summary>
    public static IReadOnlyList<TaxonomyTermChangedV1> Starter { get; } =
    [
        Term(TaxonomyFacets.Cuisine, "italian"),
        Term(TaxonomyFacets.Cuisine, "mexican"),
        Term(TaxonomyFacets.Cuisine, "thai"),
        Term(TaxonomyFacets.Cuisine, "middle-eastern", "Middle Eastern"),
        Term(TaxonomyFacets.Course, "main-dish", "Main dish"),
        Term(TaxonomyFacets.Course, "side-dish", "Side dish"),
        Term(TaxonomyFacets.MealType, "dinner"),
        Term(TaxonomyFacets.MealType, "lunch"),
        Term(TaxonomyFacets.Occasion, "weeknight"),
        Term(TaxonomyFacets.Season, "fall"),
        Term(TaxonomyFacets.Season, "winter"),
        Term(TaxonomyFacets.MainIngredient, "chicken"),
        Term(TaxonomyFacets.Technique, "braising"),
        Term(TaxonomyFacets.Technique, "grilling"),
        Term(TaxonomyFacets.Equipment, "dutch-oven", "Dutch oven"),
        Term(TaxonomyFacets.Equipment, "grill"),
    ];
}

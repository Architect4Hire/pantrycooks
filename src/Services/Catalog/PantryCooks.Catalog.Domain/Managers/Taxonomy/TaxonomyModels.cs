namespace PantryCooks.Catalog.Domain.Managers.Taxonomy;

/// <summary>One term a recipe may be given, as an editor's picker or a hub shows it.</summary>
/// <param name="Key">The key an editor names it by on a recipe — <c>italian</c> — and a hub's URL is built from.</param>
/// <param name="Name">Its words in the locale asked for.</param>
public sealed record TaxonomyTermServiceModel(string Key, string Name);

/// <summary>One facet's offered terms, by name.</summary>
/// <param name="Facet">One of <c>TaxonomyFacets</c>.</param>
/// <param name="Terms">Its active terms, ordered by name in the locale asked for.</param>
public sealed record TaxonomyFacetServiceModel(string Facet, IReadOnlyList<TaxonomyTermServiceModel> Terms);

/// <summary>
/// The managed taxonomy (<c>GET /api/v1/catalog/taxonomy</c>): every term a recipe may be given, by facet. A retired
/// term is not offered and is not here.
/// </summary>
/// <param name="Locale">The locale the names are in.</param>
/// <param name="Facets">Every facet asked for, in <c>TaxonomyFacets.All</c>'s order, each listed even when empty.</param>
public sealed record TaxonomyServiceModel(string Locale, IReadOnlyList<TaxonomyFacetServiceModel> Facets);

// Domain records: what Business and the DataLayer pass between them. Never EF entities, never HTTP shapes.

/// <summary>A term's name in one locale.</summary>
internal sealed record TaxonomyNameRecord(string Locale, string Name);

/// <summary>A hub's copy in one locale (RP.4.5), its body one text with a blank line between paragraphs.</summary>
internal sealed record TaxonomyLandingRecord(string Locale, string Lede, string Body);

/// <summary>A term as stored, with every word it has.</summary>
internal sealed record TaxonomyTermRecord(
    Guid Id,
    string Facet,
    string Key,
    string State,
    int Version,
    IReadOnlyList<TaxonomyNameRecord> Names,
    Guid? MergedIntoId,
    IReadOnlyList<TaxonomyLandingRecord> Landing,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    /// <summary>Its words in <paramref name="locale"/>, or its key for a row written around the rule that it has some.</summary>
    public string NameIn(string locale) => Names.FirstOrDefault(name => name.Locale == locale)?.Name ?? Key;
}

/// <summary>An offered term in one locale, as a public read lists it.</summary>
internal sealed record OfferedTermRecord(string Facet, string Key, string Name);

/// <summary>A valid new term, ready to store: what the starter taxonomy and an editor's create (RP.4.5) write.</summary>
internal sealed record TaxonomyTermDraft(
    Guid Id, string Facet, string Key, IReadOnlyList<TaxonomyNameRecord> Names, IReadOnlyList<TaxonomyLandingRecord>? Landing = null);

/// <summary>How a starter taxonomy load ended.</summary>
/// <param name="AlreadyApplied">This version was loaded before; nothing was written.</param>
/// <param name="Added">Terms added, each with its event.</param>
/// <param name="Skipped">Terms left out because their facet already had a term with their key.</param>
internal sealed record TaxonomyImportResult(bool AlreadyApplied, int Added, int Skipped);

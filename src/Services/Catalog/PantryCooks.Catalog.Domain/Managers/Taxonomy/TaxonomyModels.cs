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

/// <summary>A term as stored, with every name it has.</summary>
internal sealed record TaxonomyTermRecord(
    Guid Id, string Facet, string Key, string State, int Version, IReadOnlyList<TaxonomyNameRecord> Names);

/// <summary>An offered term in one locale, as a public read lists it.</summary>
internal sealed record OfferedTermRecord(string Facet, string Key, string Name);

/// <summary>A valid new term, ready to store: what the starter taxonomy writes (and RP.4.5's create will).</summary>
internal sealed record TaxonomyTermDraft(Guid Id, string Facet, string Key, IReadOnlyList<TaxonomyNameRecord> Names);

/// <summary>How a starter taxonomy load ended.</summary>
/// <param name="AlreadyApplied">This version was loaded before; nothing was written.</param>
/// <param name="Added">Terms added, each with its event.</param>
/// <param name="Skipped">Terms left out because their facet already had a term with their key.</param>
internal sealed record TaxonomyImportResult(bool AlreadyApplied, int Added, int Skipped);

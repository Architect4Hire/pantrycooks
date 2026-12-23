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

/// <summary>
/// A term's words in one locale: the name, and the landing copy of the page that browses it where an editor has
/// written one (AD-04, RP.4.5). <paramref name="Paragraphs"/> is empty where none is written, never null.
/// </summary>
internal sealed record TaxonomyNameRecord(string Locale, string Name, string? Lede, IReadOnlyList<string> Paragraphs)
{
    /// <summary>A name with no landing copy: what the starter taxonomy writes.</summary>
    public TaxonomyNameRecord(string locale, string name)
        : this(locale, name, null, [])
    {
    }
}

/// <summary>A term as stored, with every locale's words it has.</summary>
internal sealed record TaxonomyTermRecord(
    Guid Id,
    string Facet,
    string Key,
    string State,
    Guid? MergedIntoId,
    int Version,
    IReadOnlyList<TaxonomyNameRecord> Names,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>An offered term in one locale, as a public read lists it.</summary>
internal sealed record OfferedTermRecord(string Facet, string Key, string Name);

/// <summary>A valid new term, ready to store: what the starter taxonomy writes (and RP.4.5's create will).</summary>
internal sealed record TaxonomyTermDraft(Guid Id, string Facet, string Key, IReadOnlyList<TaxonomyNameRecord> Names);

/// <summary>How a starter taxonomy load ended.</summary>
/// <param name="AlreadyApplied">This version was loaded before; nothing was written.</param>
/// <param name="Added">Terms added, each with its event.</param>
/// <param name="Skipped">Terms left out because their facet already had a term with their key.</param>
internal sealed record TaxonomyImportResult(bool AlreadyApplied, int Added, int Skipped);

// --- The editors' taxonomy manager (AD-04, RP.4.5) --------------------------------------------------------------

// ViewModels: HTTP input. Every field is nullable and checked in Business, so a missing one is a field error with
// the operation's own code.

/// <summary>
/// A term's words in one locale, as the editors' screen sends them: the name a page shows it by, and the landing
/// copy of the page that browses it.
/// </summary>
/// <param name="Locale">A BCP 47 tag the catalogue serves.</param>
/// <param name="Name">The words a page shows: "Middle Eastern".</param>
/// <param name="Lede">One sentence under that page's title, or null for none.</param>
/// <param name="Paragraphs">
/// The landing copy in prose, a paragraph to an entry; null or empty for none. Blank entries are dropped, so a form
/// with three empty boxes is no copy rather than three empty paragraphs.
/// </param>
public sealed record TaxonomyTermWordsViewModel(
    string? Locale, string? Name, string? Lede = null, IReadOnlyList<string?>? Paragraphs = null);

/// <summary>
/// A new term. Its <see cref="Facet"/> and <see cref="Key"/> are chosen now and never change: the key is what an
/// editor names it by on a recipe and what a hub's URL is built from (RP.1.6). A key chosen wrongly is put right by
/// creating the term that should have been there and merging this one into it, which redirects the old address.
/// </summary>
public sealed record CreateTaxonomyTermViewModel(
    string? Facet, string? Key, IReadOnlyList<TaxonomyTermWordsViewModel?>? Words);

/// <summary>
/// The term's words and landing copy, as the editors' screen sends them, with the <see cref="Version"/> it was read
/// at. Neither the facet nor the key is here: a rename is the words, never the address.
/// </summary>
public sealed record SaveTaxonomyTermViewModel(int? Version, IReadOnlyList<TaxonomyTermWordsViewModel?>? Words);

/// <summary>
/// Merges this term into <see cref="IntoTermId"/>, each named at the version it was read at. This one is then never
/// offered again, every recipe that carried it carries the other, and its hub's address redirects to the other's.
/// </summary>
public sealed record MergeTaxonomyTermViewModel(int? Version, Guid? IntoTermId, int? IntoVersion);

/// <summary>Retires or reinstates the term, named at the version it was read at.</summary>
public sealed record TaxonomyTermStateViewModel(int? Version);

// ServiceModels: application output.

/// <summary>A term's words in one locale, as the editors' screen reads them back.</summary>
/// <param name="Locale">A BCP 47 tag the catalogue serves.</param>
/// <param name="Name">The words a page shows it by.</param>
/// <param name="Lede">One sentence under the browsing page's title, or null where none is written.</param>
/// <param name="Paragraphs">Its landing copy in prose, empty where none is written.</param>
public sealed record TaxonomyTermWordsServiceModel(
    string Locale, string Name, string? Lede, IReadOnlyList<string> Paragraphs);

/// <summary>The term a merged one now answers as.</summary>
public sealed record MergedIntoTermServiceModel(Guid Id, string Key, string Name);

/// <summary>One term in the editors' list: enough for a row, in the locale the list was read in.</summary>
public sealed record AdminTaxonomyTermSummaryServiceModel(
    Guid Id, string Facet, string Key, string Name, string State, bool HasCopy, DateTimeOffset UpdatedAt);

/// <summary>A page of the editors' list, ordered by facet then key; <see cref="NextCursor"/> is null on the last.</summary>
public sealed record AdminTaxonomyTermPageServiceModel(
    IReadOnlyList<AdminTaxonomyTermSummaryServiceModel> Items, string? NextCursor);

/// <summary>A term as its editors see it: every locale's words, its state and its <see cref="Version"/>.</summary>
public sealed record AdminTaxonomyTermServiceModel(
    Guid Id,
    string Facet,
    string Key,
    string State,
    int Version,
    MergedIntoTermServiceModel? MergedInto,
    IReadOnlyList<TaxonomyTermWordsServiceModel> Words,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>
/// What the taxonomy manager may name and how far it may go (<c>GET …/taxonomy/reference</c>): the facets, the
/// states, the locales, and the lengths the form holds itself to before the server refuses.
/// </summary>
public sealed record TaxonomyReferenceServiceModel(
    IReadOnlyList<string> Facets,
    IReadOnlyList<string> States,
    IReadOnlyList<string> Locales,
    string DefaultLocale,
    TaxonomyLimitsServiceModel Limits);

/// <summary>The lengths and counts the editors' form holds a term to.</summary>
public sealed record TaxonomyLimitsServiceModel(
    int KeyMaxLength, int NameMaxLength, int LedeMaxLength, int ParagraphMaxLength, int MaxParagraphs);

// Domain records for the editors' writes.

/// <summary>What a save writes onto a term: its words in every locale it is to have them.</summary>
internal sealed record TaxonomyTermDraftWords(IReadOnlyList<TaxonomyNameRecord> Words);

/// <summary>One term as the editors' list reads it.</summary>
internal sealed record TaxonomyTermSummaryRecord(
    Guid Id, string Facet, string Key, string Name, string State, bool HasCopy, DateTimeOffset UpdatedAt);

/// <summary>How a write to a term ended.</summary>
internal enum TaxonomyWriteStatus
{
    Saved,

    /// <summary>No term has that id.</summary>
    NotFound,

    /// <summary>The write named a version that is no longer the latest: another editor saved first.</summary>
    Stale,

    /// <summary>Its facet already has a term with that key.</summary>
    KeyTaken,

    /// <summary>The term has been merged into another and answers as it; it is no longer changed itself.</summary>
    Merged,
}

/// <summary>What a write to a term did, and the term as it now stands when it succeeded.</summary>
internal sealed record TaxonomyWriteResult(TaxonomyWriteStatus Status, TaxonomyTermRecord? Term = null)
{
    public static TaxonomyWriteResult Of(TaxonomyWriteStatus status) => new(status);
}

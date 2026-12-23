namespace PantryCooks.Catalog.Domain.Managers.Taxonomy;

// ViewModels: HTTP input (RP.4.5, AD-04). Every field is nullable and checked in Business, so a missing one is a field
// error with the rule that was broken, never a deserialization failure.

/// <summary>A term's name in one locale the catalogue serves.</summary>
public sealed record TaxonomyNameViewModel(string? Locale, string? Name);

/// <summary>A hub's landing copy in one locale: its one sentence, and its paragraphs with a blank line between each.</summary>
public sealed record TaxonomyLandingViewModel(string? Locale, string? Lede, string? Body);

/// <summary>
/// A new term. Its key is chosen here and never changed: it is what a recipe's editor names the term by and what its
/// hub's address is built from.
/// </summary>
public sealed record CreateTaxonomyTermViewModel(
    string? Facet,
    string? Key,
    IReadOnlyList<TaxonomyNameViewModel?>? Names,
    IReadOnlyList<TaxonomyLandingViewModel?>? Landing = null);

/// <summary>
/// The term's names and its hub's copy, from the version it was read at. The names are replaced. The copy is replaced
/// when it is sent and <b>kept when it is left out</b>, because prose lost to a client that did not know about it
/// cannot be put back; an empty list is what clears it (PC-390).
/// </summary>
public sealed record SaveTaxonomyTermViewModel(
    int? Version,
    IReadOnlyList<TaxonomyNameViewModel?>? Names,
    IReadOnlyList<TaxonomyLandingViewModel?>? Landing = null);

/// <summary>Retire or reinstate, from the version the term was read at.</summary>
public sealed record TaxonomyTermStateViewModel(int? Version);

/// <summary>Merge the term into another of its facet, each from the version it was read at.</summary>
public sealed record MergeTaxonomyTermViewModel(int? Version, Guid? IntoTermId, int? IntoVersion);

// ServiceModels: what the editors' routes answer.

/// <summary>A term's name in one locale.</summary>
public sealed record TaxonomyNameServiceModel(string Locale, string Name);

/// <summary>A hub's landing copy in one locale, as its editor wrote it.</summary>
/// <param name="Locale">The language it is in.</param>
/// <param name="Lede">The sentence under the hub's title, which is its page's description too.</param>
/// <param name="Body">Its paragraphs, a blank line between each.</param>
public sealed record TaxonomyLandingServiceModel(string Locale, string Lede, string Body);

/// <summary>The term a merged one stands for.</summary>
public sealed record TaxonomyMergedIntoServiceModel(Guid Id, string Key, string Name);

/// <summary>One row of the editors' list.</summary>
/// <param name="Id">The term.</param>
/// <param name="Facet">One of <c>TaxonomyFacets</c>.</param>
/// <param name="Key">Its key within its facet.</param>
/// <param name="Name">Its words in the default locale.</param>
/// <param name="State">One of <c>TaxonomyTermStates</c>.</param>
/// <param name="Version">Its version, which is what a merge into it names.</param>
/// <param name="HasHub">Whether its facet's terms each have a public hub (BR-02).</param>
/// <param name="HasLanding">Whether someone has written that hub's copy; false for a facet with no hubs.</param>
/// <param name="MergedInto">The term it stands for, when it is merged.</param>
/// <param name="UpdatedAt">When it last changed.</param>
public sealed record AdminTaxonomyTermSummaryServiceModel(
    Guid Id,
    string Facet,
    string Key,
    string Name,
    string State,
    int Version,
    bool HasHub,
    bool HasLanding,
    TaxonomyMergedIntoServiceModel? MergedInto,
    DateTimeOffset UpdatedAt);

/// <summary>A page of the editors' list, by facet and then key; <see cref="NextCursor"/> is null on the last.</summary>
public sealed record AdminTaxonomyTermPageServiceModel(
    IReadOnlyList<AdminTaxonomyTermSummaryServiceModel> Items, string? NextCursor);

/// <summary>A term as its editors see it: every locale, its hub's copy, and its version.</summary>
/// <param name="Id">The term.</param>
/// <param name="Facet">One of <c>TaxonomyFacets</c>.</param>
/// <param name="Key">Its key within its facet, which never changes.</param>
/// <param name="State">One of <c>TaxonomyTermStates</c>.</param>
/// <param name="Version">What the next change names.</param>
/// <param name="HasHub">Whether its facet's terms each have a public hub, and so whether it may carry copy.</param>
/// <param name="MergedInto">The term it stands for, when it is merged.</param>
/// <param name="Names">Its words in every locale it has them.</param>
/// <param name="Landing">Its hub's copy in every locale it is written in; empty for none.</param>
/// <param name="CreatedAt">When it was created.</param>
/// <param name="UpdatedAt">When it last changed.</param>
public sealed record AdminTaxonomyTermServiceModel(
    Guid Id,
    string Facet,
    string Key,
    string State,
    int Version,
    bool HasHub,
    TaxonomyMergedIntoServiceModel? MergedInto,
    IReadOnlyList<TaxonomyNameServiceModel> Names,
    IReadOnlyList<TaxonomyLandingServiceModel> Landing,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

// Domain records.

/// <summary>How a write to a term ended.</summary>
internal enum TaxonomyWriteStatus
{
    Saved,
    NotFound,

    /// <summary>The version named is no longer the latest, of either term a merge names.</summary>
    Stale,

    /// <summary>The term has been merged away, and is not changed again.</summary>
    Merged,

    /// <summary>The facet has, or had, a term with the key.</summary>
    KeyTaken,
}

/// <summary>A write's outcome, with the term as it now stands when it was saved.</summary>
internal sealed record TaxonomyWriteResult(TaxonomyWriteStatus Status, TaxonomyTermRecord? Term = null)
{
    public static TaxonomyWriteResult Of(TaxonomyWriteStatus status) => new(status);
}

/// <summary>What the editors' list is narrowed by.</summary>
/// <param name="Facet">One facet, or null for all.</param>
/// <param name="State">One state, or null for all.</param>
/// <param name="Query">Words its name or key contains, or null.</param>
/// <param name="After">The facet and key of the last row of the page before, or null for the first.</param>
internal sealed record TaxonomyListFilter(string? Facet, string? State, string? Query, (string Facet, string Key)? After);

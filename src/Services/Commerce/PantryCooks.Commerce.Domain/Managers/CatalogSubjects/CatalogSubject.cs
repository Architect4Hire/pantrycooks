using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Commerce.Contracts;

namespace PantryCooks.Commerce.Domain.Managers.CatalogSubjects;

/// <summary>
/// Commerce's copy of one of Catalog's equipment terms or canonical ingredients: what an affiliate link is for
/// (GR-09, RP.4.6). Platform reference data, written only from Catalog's events and its internal read.
/// </summary>
/// <remarks>
/// It holds what a link needs — a name, whether it is still offered, and what it stands for since a merge — and
/// nothing about what a food is made from or suits. A link says where to buy a thing, never that it is safe.
/// </remarks>
internal sealed class CatalogSubject
{
    /// <summary>Catalog's id, a term's or an ingredient's.</summary>
    public Guid Id { get; set; }

    /// <summary>One of <see cref="AffiliateSubjectKinds"/>.</summary>
    public required string Kind { get; set; }

    /// <summary>Catalog's key: what a recipe page names its equipment by.</summary>
    public required string Key { get; set; }

    /// <summary>Its name in the default locale, or its key where a merged one has no words left.</summary>
    public required string Name { get; set; }

    /// <summary>Catalog's word for it. A state this service has not been taught is kept, and offered nowhere.</summary>
    public required string State { get; set; }

    /// <summary>
    /// What it stands for since Catalog's editors merged it, or null. Followed on every read rather than written into
    /// the links, so a link saved in the same instant as a merge can never be left behind by it.
    /// </summary>
    public Guid? MergedIntoId { get; set; }

    /// <summary>
    /// Catalog's version of it. A concurrency token as well as the projection's order: the backfill and a delivery may
    /// read one row at once, and the one with the older facts must lose rather than overwrite.
    /// </summary>
    public int Version { get; set; }
}

/// <summary>What the columns hold, which is what Catalog's own do.</summary>
internal static class CatalogSubjectLengths
{
    public const int Code = 32;
    public const int Key = 100;
    public const int Name = 200;
}

internal sealed class CatalogSubjectConfiguration : IEntityTypeConfiguration<CatalogSubject>
{
    public void Configure(EntityTypeBuilder<CatalogSubject> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("CatalogSubjects");
        builder.HasKey(subject => subject.Id);
        builder.Property(subject => subject.Id).ValueGeneratedNever();

        builder.Property(subject => subject.Kind).IsRequired().HasMaxLength(CatalogSubjectLengths.Code);
        builder.Property(subject => subject.Key).IsRequired().HasMaxLength(CatalogSubjectLengths.Key);
        builder.Property(subject => subject.Name).IsRequired().HasMaxLength(CatalogSubjectLengths.Name);
        builder.Property(subject => subject.State).IsRequired().HasMaxLength(CatalogSubjectLengths.Code);
        builder.Property(subject => subject.Version).IsConcurrencyToken();

        // A recipe page names its equipment by key; not unique, because Catalog keeps that rule and this is a copy.
        builder.HasIndex(subject => new { subject.Kind, subject.Key }).HasDatabaseName("IX_CatalogSubjects_Key");

        // Everything that stands for a survivor.
        builder.HasIndex(subject => subject.MergedIntoId).HasDatabaseName("IX_CatalogSubjects_MergedInto");
    }
}

/// <summary>What applying one of Catalog's facts did.</summary>
public enum SubjectApplication
{
    Applied,

    /// <summary>The projection already holds this version or a newer one.</summary>
    AlreadyCurrent,

    /// <summary>A term that is not equipment: nothing is sold for a cuisine.</summary>
    NotOurs,

    /// <summary>A producer defect no retry will cure.</summary>
    Unprojectable,
}

/// <summary>One subject as Catalog's message or its internal read gives it.</summary>
internal sealed record SubjectUpdate(
    Guid Id, string Kind, string Key, string Name, string State, Guid? MergedIntoId, int Version)
{
    /// <summary>A term's update, or null when it is not equipment.</summary>
    public static SubjectUpdate? FromTerm(
        Guid id, string? facet, string? key, string? state, int version, IEnumerable<TaxonomyTermNameV1?>? names, Guid? mergedIntoId) =>
        !string.Equals(facet, TaxonomyFacets.Equipment, StringComparison.Ordinal)
            ? null
            : new SubjectUpdate(
                id,
                AffiliateSubjectKinds.Equipment,
                key ?? string.Empty,
                NameOr(names?.FirstOrDefault(name => name?.Locale == TaxonomyLocales.Default)?.Name, key),
                state ?? string.Empty,
                state == TaxonomyTermStates.Merged ? mergedIntoId : null,
                version);

    public static SubjectUpdate FromIngredient(
        Guid id, string? key, string? state, Guid? mergedIntoId, int version, IEnumerable<IngredientNameV1?>? names) => new(
        id,
        AffiliateSubjectKinds.Ingredient,
        key ?? string.Empty,
        NameOr(names?.FirstOrDefault(name => name?.Locale == TaxonomyLocales.Default)?.Singular, key),
        state ?? string.Empty,
        state == IngredientStates.Merged ? mergedIntoId : null,
        version);

    /// <summary>What makes it impossible to keep, or null.</summary>
    public string? Problem() =>
        Id == Guid.Empty ? "no id"
        : string.IsNullOrWhiteSpace(Key) || Key.Length > CatalogSubjectLengths.Key
            || string.IsNullOrWhiteSpace(State) || State.Length > CatalogSubjectLengths.Code
            || Name.Length > CatalogSubjectLengths.Name ? "a key, name or state that is missing or too long"
        : Version < 1 ? "no version"
        : MergedIntoId == Id ? "it is merged into itself"
        : State == TaxonomyTermStates.Merged && MergedIntoId is null ? "it is merged and names nothing it was merged into"
        : null;

    private static string NameOr(string? name, string? key) => string.IsNullOrWhiteSpace(name) ? key ?? string.Empty : name.Trim();
}

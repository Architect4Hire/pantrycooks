using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace PantryCooks.Household.Domain.Managers.Catalog;

/// <summary>
/// Household's copy of one of Catalog's canonical ingredients (SL-04, RP.5.4): which aisle a shopping list puts it in.
/// Platform reference data, nobody's: filled from Catalog's internal read when the service starts and kept by
/// <c>Catalog.IngredientChanged</c>, each applied only when its version is newer than what is held, so a list read never
/// asks Catalog anything (<c>.claude/rules/pantry.md</c>).
/// </summary>
public sealed class CatalogIngredient
{
    public Guid Id { get; set; }

    /// <summary>The key a shopping list line names it by: "milk".</summary>
    public string Key { get; set; } = string.Empty;

    public string State { get; set; } = string.Empty;

    /// <summary>The ingredient a merged one answers as; its aisle is that one's.</summary>
    public Guid? MergedIntoId { get; set; }

    public int Version { get; set; }

    /// <summary>Catalog's aisle key, or null when an editor has not placed it.</summary>
    public string? AisleKey { get; set; }
}

/// <summary>One of Catalog's aisles, with its name and its place in the catalogue's own order (RP.5.4).</summary>
public sealed class CatalogAisle
{
    public string Key { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public int Position { get; set; }
}

/// <summary>One ingredient's facts as they arrive, by event or by the backfill: Household's own shape, mapped at the edge.</summary>
internal sealed record CatalogIngredientUpdate(Guid Id, string Key, string State, Guid? MergedIntoId, int Version, string? AisleKey)
{
    /// <summary>Why the update cannot be kept, or null: a producer defect no retry will cure.</summary>
    public string? Problem() =>
        Id == Guid.Empty ? "no ingredient id"
        : string.IsNullOrWhiteSpace(Key) || Key.Length > CatalogCopyLimits.Key ? "no usable key"
        : string.IsNullOrWhiteSpace(State) || State.Length > CatalogCopyLimits.State ? "no usable state"
        : Version < 1 ? "no version"
        : AisleKey is { Length: > CatalogCopyLimits.Key } ? "an aisle key too long"
        : null;
}

/// <summary>One aisle as Catalog answers it.</summary>
internal sealed record CatalogAisleUpdate(string Key, string Name, int Position);

/// <summary>What applying an update came to.</summary>
public enum CatalogApplication
{
    Applied,
    AlreadyCurrent,
    Unprojectable,
}

public static class CatalogCopyLimits
{
    public const int Key = 120;

    public const int State = 20;

    public const int AisleName = 120;

    /// <summary>The aisle every line nobody can place goes to, never hidden (RP.5.4). Catalog's own key for it.</summary>
    public const string OtherAisle = "other";

    /// <summary>Its name, when the copy has not been filled yet.</summary>
    public const string OtherAisleName = "Other";
}

internal sealed class CatalogIngredientConfiguration : IEntityTypeConfiguration<CatalogIngredient>
{
    public void Configure(EntityTypeBuilder<CatalogIngredient> builder)
    {
        builder.ToTable("CatalogIngredients");
        builder.HasKey(ingredient => ingredient.Id);
        builder.Property(ingredient => ingredient.Id).ValueGeneratedNever();
        builder.Property(ingredient => ingredient.Key).HasMaxLength(CatalogCopyLimits.Key).IsRequired();
        builder.Property(ingredient => ingredient.State).HasMaxLength(CatalogCopyLimits.State).IsRequired();
        builder.Property(ingredient => ingredient.AisleKey).HasMaxLength(CatalogCopyLimits.Key);

        // Not unique: a key is never reused in Catalog, but two deliveries out of order may briefly disagree.
        builder.HasIndex(ingredient => ingredient.Key);
    }
}

internal sealed class CatalogAisleConfiguration : IEntityTypeConfiguration<CatalogAisle>
{
    public void Configure(EntityTypeBuilder<CatalogAisle> builder)
    {
        builder.ToTable("CatalogAisles");
        builder.HasKey(aisle => aisle.Key);
        builder.Property(aisle => aisle.Key).HasMaxLength(CatalogCopyLimits.Key);
        builder.Property(aisle => aisle.Name).HasMaxLength(CatalogCopyLimits.AisleName).IsRequired();
    }
}

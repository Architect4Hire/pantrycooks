using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.Household.Domain.Managers.Catalog;
using PantryCooks.Household.Domain.Managers.Households;
using PantryCooks.Household.Domain.Managers.ShoppingLists;

namespace PantryCooks.Household.Domain.Managers.Stores;

/// <summary>
/// A shop a household goes to (SL-04, RP.5.4), with the order its aisles are walked in. The household's own, by the name
/// its people call it: nothing here is a grocery partner's, which is Commerce's (RP.8).
/// </summary>
public sealed class Store : IHouseholdOwned
{
    public Guid Id { get; set; }

    public Guid HouseholdId { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>Rises with every change, so two people reordering one store cannot overwrite each other unawares.</summary>
    public int Version { get; set; } = 1;

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>One aisle's place in a store's order. An aisle the store has not placed follows them, in Catalog's order.</summary>
public sealed class StoreAisle : IHouseholdOwned
{
    public Guid StoreId { get; set; }

    public Guid HouseholdId { get; set; }

    public string AisleKey { get; set; } = string.Empty;

    public int Position { get; set; }
}

public static class StoreLimits
{
    /// <summary>How many stores a household keeps: more than any household shops at.</summary>
    public const int MaxStores = 20;

    public const int Name = 60;
}

internal sealed class StoreConfiguration : IEntityTypeConfiguration<Store>
{
    public void Configure(EntityTypeBuilder<Store> builder)
    {
        builder.ToTable("Stores");
        builder.HasKey(store => store.Id);
        builder.Property(store => store.Id).ValueGeneratedNever();
        builder.Property(store => store.Name).HasMaxLength(StoreLimits.Name).IsRequired();
        builder.HasOne<HouseholdRoot>().WithMany().HasForeignKey(store => store.HouseholdId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(store => store.HouseholdId);
    }
}

internal sealed class StoreAisleConfiguration : IEntityTypeConfiguration<StoreAisle>
{
    public void Configure(EntityTypeBuilder<StoreAisle> builder)
    {
        builder.ToTable("StoreAisles");
        builder.HasKey(aisle => new { aisle.StoreId, aisle.AisleKey });
        builder.Property(aisle => aisle.AisleKey).HasMaxLength(CatalogCopyLimits.Key);

        // The household's key cascades; the store's is NoAction because SQL Server allows one cascade path to a row, and
        // deleting a store deletes its order in the same transaction (StoreDataLayer).
        builder.HasOne<HouseholdRoot>().WithMany().HasForeignKey(aisle => aisle.HouseholdId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Store>().WithMany().HasForeignKey(aisle => aisle.StoreId).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(aisle => aisle.HouseholdId);
    }
}

/// <summary>The store a list is being shopped at: NoAction, as above; a store's deletion clears it first.</summary>
internal static class ShoppingListStoreConfiguration
{
    public static void Configure(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<ShoppingList>()
            .HasOne<Store>().WithMany().HasForeignKey(list => list.StoreId).OnDelete(DeleteBehavior.NoAction);
}

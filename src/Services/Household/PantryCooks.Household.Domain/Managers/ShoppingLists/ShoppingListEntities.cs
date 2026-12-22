using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.Household.Domain.Managers.Households;

namespace PantryCooks.Household.Domain.Managers.ShoppingLists;

/// <summary>
/// A household's shopping list (SL-01, RP.5.2). One to a household until named lists arrive (SL-05, RP.5.5), made the
/// first time anybody asks for it.
/// </summary>
public sealed class ShoppingList : IHouseholdOwned
{
    public Guid Id { get; set; }

    public Guid HouseholdId { get; set; }

    public string Name { get; set; } = ShoppingListLimits.DefaultName;

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// One thing to buy, as the page it came from said it (PC-415). Its amount is the one the cook was looking at, kept in
/// structure beside the words so the next prompt can merge lines; a line whose amount Recipes left in its words is kept
/// as those words, so no amount is lost.
/// </summary>
public sealed class ShoppingListLine : IHouseholdOwned
{
    public Guid Id { get; set; }

    public Guid HouseholdId { get; set; }

    public Guid ListId { get; set; }

    /// <summary>What it is: an ingredient's name, or the whole line when the amount is in its words.</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>The measure as the cook read it — "480 ml", "3" — or null when there is none apart from the words.</summary>
    public string? Amount { get; set; }

    /// <summary><c>amount</c> or <c>range</c>, with <see cref="Numerator"/> over <see cref="Denominator"/> its value or low.</summary>
    public string? QuantityKind { get; set; }

    public long? Numerator { get; set; }

    public long? Denominator { get; set; }

    public long? HighNumerator { get; set; }

    public long? HighDenominator { get; set; }

    /// <summary>Catalog's unit key the amount is in, or null for a count of things.</summary>
    public string? Unit { get; set; }

    /// <summary>Catalog's ingredient, when Recipes was sure of it.</summary>
    public string? IngredientKey { get; set; }

    /// <summary>The recipe it came from: what the list says it is "for".</summary>
    public Guid? RecipeId { get; set; }

    public Guid? RecipeLineId { get; set; }

    public string? RecipeTitle { get; set; }

    public string? RecipeSlug { get; set; }

    public DateTimeOffset AddedAt { get; set; }

    /// <summary>Who added it. Read by nobody yet; who-added attribution is SL-06's (RP.5.7).</summary>
    public Guid? AddedByAccountId { get; set; }

    /// <summary>When it was ticked off, or null. Ticking a ticked line keeps the first time.</summary>
    public DateTimeOffset? CheckedAt { get; set; }

    public Guid? CheckedByAccountId { get; set; }
}

public static class ShoppingListLimits
{
    public const string DefaultName = "Shopping list";

    public const int Name = 60;

    /// <summary>How many lines one list holds: a long shop, and a bound on a page nobody can scroll.</summary>
    public const int MaxLines = 500;

    /// <summary>How many lines one recipe adds at once.</summary>
    public const int MaxLinesFromOneRecipe = 200;

    public const int Label = 500;

    public const int Amount = 80;
}

internal sealed class ShoppingListConfiguration : IEntityTypeConfiguration<ShoppingList>
{
    public void Configure(EntityTypeBuilder<ShoppingList> builder)
    {
        builder.ToTable("ShoppingLists");
        builder.HasKey(list => list.Id);
        builder.Property(list => list.Id).ValueGeneratedNever();
        builder.Property(list => list.Name).HasMaxLength(ShoppingListLimits.Name).IsRequired();
        builder.HasOne<HouseholdRoot>().WithMany().HasForeignKey(list => list.HouseholdId).OnDelete(DeleteBehavior.Cascade);

        // One list to a household, which makes "the first read makes it" safe however many ask at once. Named lists
        // (RP.5.5) take this away.
        builder.HasIndex(list => list.HouseholdId).IsUnique();
    }
}

internal sealed class ShoppingListLineConfiguration : IEntityTypeConfiguration<ShoppingListLine>
{
    public void Configure(EntityTypeBuilder<ShoppingListLine> builder)
    {
        builder.ToTable("ShoppingListLines");
        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).ValueGeneratedNever();
        builder.Property(line => line.Label).HasMaxLength(ShoppingListLimits.Label).IsRequired();
        builder.Property(line => line.Amount).HasMaxLength(ShoppingListLimits.Amount);
        builder.Property(line => line.QuantityKind).HasMaxLength(10);
        builder.Property(line => line.Unit).HasMaxLength(40);
        builder.Property(line => line.IngredientKey).HasMaxLength(120);
        builder.Property(line => line.RecipeTitle).HasMaxLength(200);
        builder.Property(line => line.RecipeSlug).HasMaxLength(200);

        // The household's own key and the list's, so deleting either takes the lines; the list's is NoAction because SQL
        // Server allows one cascade path to a row, and the household's already reaches it.
        builder.HasOne<HouseholdRoot>().WithMany().HasForeignKey(line => line.HouseholdId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ShoppingList>().WithMany().HasForeignKey(line => line.ListId).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(line => new { line.HouseholdId, line.ListId, line.AddedAt });
        builder.HasIndex(line => line.ListId);
        builder.HasIndex(line => line.AddedByAccountId);
        builder.HasIndex(line => line.CheckedByAccountId);
    }
}

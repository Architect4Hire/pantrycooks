using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.Household.Domain.Managers.Households;

namespace PantryCooks.Household.Domain.Managers.ShoppingLists;

/// <summary>
/// A household's shopping list (SL-01, RP.5.2). A household keeps several, each with a name its people chose — the weekly
/// shop, Costco, the party (SL-05, RP.5.5) — and always at least one: the first is made the first time anybody asks.
/// </summary>
public sealed class ShoppingList : IHouseholdOwned
{
    public Guid Id { get; set; }

    public Guid HouseholdId { get; set; }

    public string Name { get; set; } = ShoppingListLimits.DefaultName;

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>The household's store it is being shopped at, whose aisle order it is read in; null for Catalog's (RP.5.4).</summary>
    public Guid? StoreId { get; set; }
}

/// <summary>
/// One thing to buy, as the page it came from said it (PC-415). Its amount is the one the cook was looking at, kept in
/// structure beside the words so a read can add lines up (RP.5.3, <see cref="ShoppingListMerge"/>); a line whose amount
/// Recipes left in its words is kept as those words, so no amount is lost.
/// </summary>
public sealed class ShoppingListLine : IHouseholdOwned
{
    public Guid Id { get; set; }

    public Guid HouseholdId { get; set; }

    public Guid ListId { get; set; }

    /// <summary>
    /// What it is: an ingredient's name, the whole line when the amount is in its words, or what a cook typed, as they
    /// typed it (RP.5.6).
    /// </summary>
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

    /// <summary>Catalog's ingredient, when Recipes was sure of it, or when the cook who typed the line chose it (RP.5.6).</summary>
    public string? IngredientKey { get; set; }

    /// <summary>That ingredient's name, which the lines naming it are listed under (RP.5.3); null on a line added before.</summary>
    public string? IngredientName { get; set; }

    /// <summary>
    /// Whether <see cref="Amount"/> is nothing but a count — "3", "2 cloves" — and so may be added to another counting in
    /// the same word (RP.5.3). False on a line added before RP.5.3, which then stands alone rather than be guessed at.
    /// </summary>
    public bool PlainCount { get; set; }

    /// <summary>The word a plain count counts in, singular and lower case ("clove"), or null when it counts the thing itself.</summary>
    public string? CountWord { get; set; }

    /// <summary>The recipe it came from: what the list says it is "for". Null on a line a cook typed (RP.5.6).</summary>
    public Guid? RecipeId { get; set; }

    public Guid? RecipeLineId { get; set; }

    public string? RecipeTitle { get; set; }

    public string? RecipeSlug { get; set; }

    /// <summary>
    /// The planned meal this line was built from (MP-02, RP.5.10), or null when a cook added the recipe from its own
    /// page or typed the line. It is what makes building the week's list twice add it once: one line per planned meal
    /// per recipe line, which the database holds to (PC-472). A recipe planned for two meals buys for both, because
    /// those are two planned meals.
    /// </summary>
    public Guid? PlanSlotId { get; set; }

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

    /// <summary>How many lists a household keeps (RP.5.5): more than any household shops from.</summary>
    public const int MaxLists = 20;

    /// <summary>How many lines one list holds: a long shop, and a bound on a page nobody can scroll.</summary>
    public const int MaxLines = 500;

    /// <summary>How many lines one recipe adds at once.</summary>
    public const int MaxLinesFromOneRecipe = 200;

    public const int Label = 500;

    /// <summary>How long one thing a cook types may be (RP.5.6): a line of a list, not a note.</summary>
    public const int Typed = 200;

    public const int Amount = 80;

    public const int IngredientName = 200;

    public const int CountWord = 50;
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

        // Several to a household since RP.5.5: the first read takes the household's row before it makes the first list,
        // which is what keeps two people opening it at once to one list, and names are one each by the same lock.
        builder.HasIndex(list => list.HouseholdId);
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
        builder.Property(line => line.IngredientName).HasMaxLength(ShoppingListLimits.IngredientName);
        builder.Property(line => line.CountWord).HasMaxLength(ShoppingListLimits.CountWord);
        builder.Property(line => line.RecipeTitle).HasMaxLength(200);
        builder.Property(line => line.RecipeSlug).HasMaxLength(200);

        // The household's own key and the list's, so deleting either takes the lines; the list's is NoAction because SQL
        // Server allows one cascade path to a row, and the household's already reaches it.
        builder.HasOne<HouseholdRoot>().WithMany().HasForeignKey(line => line.HouseholdId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ShoppingList>().WithMany().HasForeignKey(line => line.ListId).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(line => new { line.HouseholdId, line.ListId, line.AddedAt });

        // One line per planned meal per recipe line (MP-02, RP.5.10): building the week twice builds it once, in the
        // database and not only in the code above it. Only of the lines a build wrote; every other line has no plan.
        builder.HasIndex(line => new { line.HouseholdId, line.ListId, line.PlanSlotId, line.RecipeLineId })
            .IsUnique()
            .HasFilter("[PlanSlotId] IS NOT NULL AND [RecipeLineId] IS NOT NULL");

        builder.HasIndex(line => line.PlanSlotId);
        builder.HasIndex(line => line.ListId);
        builder.HasIndex(line => line.AddedByAccountId);
        builder.HasIndex(line => line.CheckedByAccountId);
    }
}

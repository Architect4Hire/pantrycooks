using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace PantryCooks.Recipes.Domain.Managers.Tags;

/// <summary>
/// An ingredient whose allergen or diet answers have changed in Catalog, and whose published recipes have therefore
/// to say their tags again (RP.1.16, PC-197). A recipe's tags are computed on every read (PC-149), so nothing in the
/// recipe changes when Catalog corrects an answer — and a consumer's copy, Search's index among them, would go on
/// saying a recipe is free of milk after Catalog has said it is not.
/// </summary>
/// <remarks>
/// <para>
/// A row is written in the same transaction as the projection's own change, by the consumer of
/// <c>Catalog.IngredientChanged.v1</c> and by the startup backfill, and only when the answers really differ from the
/// ones held: an ingredient renamed, or a word added, moves no tag.
/// </para>
/// <para>
/// It is a queue, not a log: <c>RecipeTagRefreshSweep</c> re-publishes the recipes a page at a time, keeps its place
/// in <see cref="ResumeAfterRecipeId"/>, and deletes the row when it has finished. A further change while a pass is
/// running clears that place, because the recipes the pass has already been through carry the answers it started
/// with.
/// </para>
/// </remarks>
public sealed class RecipeTagRefresh
{
    /// <summary>Catalog's ingredient whose answers changed.</summary>
    public Guid IngredientId { get; set; }

    /// <summary>When the change arrived; the oldest is swept first, so no ingredient is starved.</summary>
    public DateTimeOffset QueuedAt { get; set; }

    /// <summary>The last recipe this pass re-published, to carry on after; null before the first page.</summary>
    public Guid? ResumeAfterRecipeId { get; set; }
}

internal sealed class RecipeTagRefreshConfiguration : IEntityTypeConfiguration<RecipeTagRefresh>
{
    public void Configure(EntityTypeBuilder<RecipeTagRefresh> builder)
    {
        builder.ToTable("RecipeTagRefreshes");
        builder.HasKey(refresh => refresh.IngredientId);
        builder.Property(refresh => refresh.IngredientId).ValueGeneratedNever();
        builder.Property(refresh => refresh.QueuedAt).IsRequired();

        // No foreign key to the projected ingredient: a row is work to do, and it outlives a merge that takes the
        // ingredient's own row over.
        builder.HasIndex(refresh => refresh.QueuedAt).HasDatabaseName("IX_RecipeTagRefreshes_Queued");
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace PantryCooks.Recipes.Domain.Managers.Recipes;

/// <summary>
/// Both group tables, which differ only in their name: one row per group, in the order the editor put them, with
/// the recipe's own key.
/// </summary>
/// <remarks>
/// Neither index here is unique. Two groups of one recipe may not share a name, and that is checked in
/// <see cref="RecipeGroupRules"/> so the editor is told which group and which field: an index would answer the same
/// question with an exception, and would answer it case-sensitively on one database and not on another. Positions
/// are contiguous and distinct for the reason given below. Both rules hold under concurrency without an index,
/// because every change to a recipe's groups goes through the recipe's own <c>Version</c> token and two editors
/// cannot both win.
/// </remarks>
internal abstract class RecipeGroupConfiguration<TGroup> : IEntityTypeConfiguration<TGroup>
    where TGroup : RecipeGroup
{
    protected abstract string TableName { get; }

    /// <summary>
    /// What hangs from this kind of group — its lines or its steps — which cascades from it, so deleting a group
    /// takes its contents with it (PC-118). Declared per kind because the two kinds hold different rows.
    /// </summary>
    protected abstract void Contents(EntityTypeBuilder<TGroup> builder);

    public void Configure(EntityTypeBuilder<TGroup> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable(TableName);
        builder.HasKey(group => group.Id);
        builder.Property(group => group.Id).ValueGeneratedNever();

        builder.Property(group => group.Name).HasMaxLength(RecipeLengths.GroupName);
        builder.Property(group => group.Position).IsRequired();
        builder.Property(group => group.CreatedAt).IsRequired();

        // The groups in order, read with the recipe. Not unique, deliberately: a reorder keeps the same rows and
        // swaps their positions, which is a cycle of updates no order of statements satisfies while a unique index
        // is watching. Positions are contiguous and distinct per recipe because one method writes them
        // (`RecipeRepository.ApplyGroupsAsync`) and the recipe's own `Version` token means two editors cannot both
        // write them; the ordering tests are what hold that.
        builder.HasIndex(group => new { group.RecipeId, group.Position })
            .HasDatabaseName($"IX_{TableName}_Recipe_Position");

        Contents(builder);
    }
}

internal sealed class RecipeIngredientGroupConfiguration : RecipeGroupConfiguration<RecipeIngredientGroup>
{
    protected override string TableName => "RecipeIngredientGroups";

    protected override void Contents(EntityTypeBuilder<RecipeIngredientGroup> builder) =>
        builder.HasMany(group => group.Lines).WithOne()
            .HasForeignKey(line => line.IngredientGroupId)
            .OnDelete(DeleteBehavior.Cascade);
}

internal sealed class RecipeStepGroupConfiguration : RecipeGroupConfiguration<RecipeStepGroup>
{
    protected override string TableName => "RecipeStepGroups";

    protected override void Contents(EntityTypeBuilder<RecipeStepGroup> builder) =>
        builder.HasMany(group => group.Steps).WithOne()
            .HasForeignKey(step => step.StepGroupId)
            .OnDelete(DeleteBehavior.Cascade);
}

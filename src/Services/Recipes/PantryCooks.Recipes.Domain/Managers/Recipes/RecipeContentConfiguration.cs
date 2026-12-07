using PantryCooks.Recipes.Domain.Managers.Parsing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace PantryCooks.Recipes.Domain.Managers.Recipes;

/// <summary>
/// A recipe's ingredient lines: one row per line, in the order its author put them, inside the group that holds it.
/// </summary>
/// <remarks>
/// <para>
/// The line hangs from its <b>group</b> and not from the recipe. <c>RecipeId</c> is a denormalised, indexed column
/// with no foreign key of its own, because two cascading paths into one table are what SQL Server refuses: the
/// group already cascades from the recipe, so <c>Recipes → RecipeIngredientGroups → RecipeIngredientLines</c> is
/// one chain and deleting either end still takes the lines with it (PC-118).
/// </para>
/// <para>
/// The position index is not unique, for PC-112's reason: a reorder keeps the same rows and swaps their positions,
/// which no order of statements satisfies while a unique index is watching. Positions are contiguous from 1 within
/// each group because one method writes them, under the recipe's own <c>Version</c> token.
/// </para>
/// </remarks>
internal sealed class RecipeIngredientLineConfiguration : IEntityTypeConfiguration<RecipeIngredientLine>
{
    public void Configure(EntityTypeBuilder<RecipeIngredientLine> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("RecipeIngredientLines");
        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).ValueGeneratedNever();

        builder.Property(line => line.Text).IsRequired().HasMaxLength(RecipeLengths.IngredientLineText);
        builder.Property(line => line.Position).IsRequired();
        builder.Property(line => line.CreatedAt).IsRequired();

        // RP.1.8's parse (PC-142), bounded by the family schema's own limits (PF-04).
        builder.Property(line => line.ParseStatus).HasMaxLength(RecipeParseLengths.Status);
        builder.Property(line => line.ParseReasons).HasMaxLength(RecipeParseLengths.Reasons);
        builder.Property(line => line.ParserVersion).HasMaxLength(RecipeParseLengths.ParserVersion);
        builder.Property(line => line.QuantityKind).HasMaxLength(RecipeParseLengths.QuantityKind);
        builder.Property(line => line.UnitKey).HasMaxLength(RecipeParseLengths.UnitKey);
        builder.Property(line => line.UnitText).HasMaxLength(RecipeParseLengths.UnitText);
        builder.Property(line => line.Item).HasMaxLength(RecipeParseLengths.Item);
        builder.Property(line => line.Preparation).HasMaxLength(RecipeParseLengths.Preparation);
        builder.Property(line => line.IsOptional).IsRequired();

        // The editors' review queue (PC-145): every line a person has still to look at, oldest first.
        builder.HasIndex(line => new { line.ParseStatus, line.Id }).HasDatabaseName("IX_RecipeIngredientLines_ParseStatus");

        // Every line that names one ingredient: what a merge's rewrite and pantry match will read by.
        builder.HasIndex(line => line.IngredientId)
            .HasFilter("[IngredientId] IS NOT NULL")
            .HasDatabaseName("IX_RecipeIngredientLines_Ingredient");

        // The lines of one group, in order, read with the recipe.
        builder.HasIndex(line => new { line.IngredientGroupId, line.Position })
            .HasDatabaseName("IX_RecipeIngredientLines_Group_Position");

        // Every line of one recipe in one seek: what a step's reference is checked against, and what a save reads
        // before it decides which lines survive.
        builder.HasIndex(line => line.RecipeId).HasDatabaseName("IX_RecipeIngredientLines_Recipe");
    }
}

/// <summary>A recipe's steps: the same shape, hanging from the step group that holds each.</summary>
internal sealed class RecipeStepConfiguration : IEntityTypeConfiguration<RecipeStep>
{
    public void Configure(EntityTypeBuilder<RecipeStep> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("RecipeSteps");
        builder.HasKey(step => step.Id);
        builder.Property(step => step.Id).ValueGeneratedNever();

        builder.Property(step => step.Text).IsRequired().HasMaxLength(RecipeLengths.StepText);
        builder.Property(step => step.Position).IsRequired();
        builder.Property(step => step.CreatedAt).IsRequired();

        builder.HasIndex(step => new { step.StepGroupId, step.Position })
            .HasDatabaseName("IX_RecipeSteps_Group_Position");

        builder.HasIndex(step => step.RecipeId).HasDatabaseName("IX_RecipeSteps_Recipe");

        // Which steps show a given picture, so an account's erasure takes its photographs off every step that
        // showed one without reading every step in the schema (PC-119).
        builder.HasIndex(step => step.PictureAssetId)
            .HasFilter("[PictureAssetId] IS NOT NULL")
            .HasDatabaseName("IX_RecipeSteps_Picture");

        // Client cascade, deliberately: the database's own cascade into the reference table comes from the line
        // (PC-118), and a second one from here would be the second path SQL Server refuses. EF still removes a
        // deleted step's references, because the save that deletes a step has them tracked.
        builder.HasMany(step => step.IngredientLines).WithOne()
            .HasForeignKey(reference => reference.StepId)
            .OnDelete(DeleteBehavior.ClientCascade);
    }
}

/// <summary>
/// Which ingredient lines a step uses. The pair is the key, so one step cannot reference one line twice.
/// </summary>
/// <remarks>
/// The line's foreign key cascades in the database. A line's deletion therefore takes every reference to it with
/// it, whatever code does or forgets, which is what makes "a reference to a removed ingredient line is never left
/// dangling" a property of the schema rather than a rule somebody has to remember (PC-118). The application drops
/// the reference itself, in the save that removes the line, so that the editor is told; the cascade is the floor
/// under that and not the mechanism.
/// </remarks>
internal sealed class RecipeStepIngredientLineConfiguration : IEntityTypeConfiguration<RecipeStepIngredientLine>
{
    public void Configure(EntityTypeBuilder<RecipeStepIngredientLine> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("RecipeStepIngredientLines");
        builder.HasKey(reference => new { reference.StepId, reference.IngredientLineId })
            .HasName("PK_RecipeStepIngredientLines");

        builder.Property(reference => reference.Position).IsRequired();

        builder.HasOne<RecipeIngredientLine>().WithMany()
            .HasForeignKey(reference => reference.IngredientLineId)
            .OnDelete(DeleteBehavior.Cascade);

        // Which steps use one line: what the recipe page highlights from, and what a line's removal looks up.
        builder.HasIndex(reference => reference.IngredientLineId)
            .HasDatabaseName("IX_RecipeStepIngredientLines_Line");
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace PantryCooks.Editorial.Domain.Managers.TestKitchen;

internal sealed class RecipeTestConfiguration : IEntityTypeConfiguration<RecipeTest>
{
    public void Configure(EntityTypeBuilder<RecipeTest> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("RecipeTests");

        // The recipe is the key, so one verdict per recipe is the database's rule: recording a test twice writes one
        // row rather than two the desk would then have to choose between.
        builder.HasKey(test => test.RecipeId);
        builder.Property(test => test.RecipeId).ValueGeneratedNever();

        builder.Property(test => test.RecipeTitle).IsRequired().HasMaxLength(RecipeTestLengths.RecipeTitle);
        builder.Property(test => test.RecipeSlug).IsRequired().HasMaxLength(RecipeTestLengths.RecipeSlug);
        builder.Property(test => test.Notes).HasMaxLength(RecipeTestLengths.Notes);

        // The version settles a race in the database, as the workflow's does: two testers who read one verdict and
        // both wrote would otherwise both commit, and the second would silently replace the first's notes.
        builder.Property(test => test.Version).IsConcurrencyToken();

        // The desk's own page: every verdict, newest change first.
        builder.HasIndex(test => test.UpdatedAt).HasDatabaseName("IX_RecipeTests_Updated");

        // What the erasure finds.
        builder.HasIndex(test => test.TesterAccountId).HasDatabaseName("IX_RecipeTests_Tester");
    }
}

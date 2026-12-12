using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Domain.Managers.RecipeBox;

internal sealed class RecipeBoxFolderConfiguration : IEntityTypeConfiguration<RecipeBoxFolder>
{
    public void Configure(EntityTypeBuilder<RecipeBoxFolder> builder)
    {
        builder.ToTable("RecipeBoxFolders");
        builder.HasKey(folder => folder.Id);
        builder.Property(folder => folder.Id).ValueGeneratedNever();

        builder.Property(folder => folder.AccountId).IsRequired();
        builder.Property(folder => folder.Name).IsRequired().HasMaxLength(RecipeBoxLimits.FolderName);
        builder.Property(folder => folder.NormalizedName).IsRequired().HasMaxLength(RecipeBoxLimits.FolderName);
        builder.Property(folder => folder.CreatedAt).IsRequired();
        builder.Property(folder => folder.UpdatedAt).IsRequired();
        builder.Property(folder => folder.Version).IsConcurrencyToken();

        // One shelf of a name per account, enforced by the database rather than by the code that writes it. Its
        // leading column is the owner key, so it is also the index the account's folders are listed from.
        builder.HasIndex(folder => new { folder.AccountId, folder.NormalizedName })
            .IsUnique()
            .HasDatabaseName("UX_RecipeBoxFolders_Account_Name");
    }
}

internal sealed class RecipeBoxSaveConfiguration : IEntityTypeConfiguration<RecipeBoxSave>
{
    public void Configure(EntityTypeBuilder<RecipeBoxSave> builder)
    {
        builder.ToTable("RecipeBoxSaves");
        builder.HasKey(save => save.Id);
        builder.Property(save => save.Id).ValueGeneratedNever();

        builder.Property(save => save.AccountId).IsRequired();
        builder.Property(save => save.RecipeId).IsRequired();
        builder.Property(save => save.RecipeTitle).IsRequired().HasMaxLength(RecipeLengths.Title);
        builder.Property(save => save.Note).HasMaxLength(RecipeBoxLimits.Note);
        builder.Property(save => save.SavedAt).IsRequired();
        builder.Property(save => save.UpdatedAt).IsRequired();
        builder.Property(save => save.Version).IsConcurrencyToken();

        // One save per recipe per account: saving a recipe twice is the same save, which is what makes the route
        // idempotent in the database and not only in the code above it.
        builder.HasIndex(save => new { save.AccountId, save.RecipeId })
            .IsUnique()
            .HasDatabaseName("UX_RecipeBoxSaves_Account_Recipe");

        // The box's own order: one account's saves, newest first, and the page after a cursor.
        builder.HasIndex(save => new { save.AccountId, save.SavedAt, save.Id })
            .HasDatabaseName("IX_RecipeBoxSaves_Account_SavedAt");

        // The same inside one folder.
        builder.HasIndex(save => new { save.AccountId, save.FolderId, save.SavedAt, save.Id })
            .HasDatabaseName("IX_RecipeBoxSaves_Account_Folder_SavedAt");

        // No navigation, and no foreign key to Recipes: a save points at a recipe by id, and a recipe that is gone
        // leaves the save behind as "no longer available" rather than taking it with it (RP.1.19).
        //
        // Deleting a folder sets its saves' FolderId to null — they become unsorted, and nothing a cook saved is
        // ever lost to tidying up. The query filter is what keeps a save and its folder in one account: a folder is
        // only ever found through the caller's own filtered read.
        builder.HasOne<RecipeBoxFolder>().WithMany()
            .HasForeignKey(save => save.FolderId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Domain.Managers.Pictures;

internal sealed class RecipePictureConfiguration : IEntityTypeConfiguration<RecipePicture>
{
    public void Configure(EntityTypeBuilder<RecipePicture> builder)
    {
        builder.ToTable("RecipePictures");

        // Media's asset id is the key: the projection holds one row per picture, whatever order the events arrive in.
        builder.HasKey(picture => picture.AssetId);
        builder.Property(picture => picture.AssetId).ValueGeneratedNever();

        // The author key of the pictures an account uploaded, required and indexed: it is what the account's
        // deletion finds them by (.claude/rules/tenancy.md, "Persistence").
        builder.Property(picture => picture.OwnerAccountId).IsRequired();
        builder.HasIndex(picture => picture.OwnerAccountId).HasDatabaseName("IX_RecipePictures_Owner");

        builder.Property(picture => picture.Purpose).IsRequired().HasMaxLength(RecipeLengths.Code);
        builder.Property(picture => picture.AltText).HasMaxLength(RecipeLengths.AltText);
        builder.Property(picture => picture.RightsHolder).HasMaxLength(RecipeLengths.Credit);
        builder.Property(picture => picture.Attribution).HasMaxLength(RecipeLengths.Credit);
        builder.Property(picture => picture.ReadyAt).IsRequired();
        builder.Property(picture => picture.ObservedAt).IsRequired();

        builder.HasMany(picture => picture.Renditions).WithOne()
            .HasForeignKey(rendition => rendition.AssetId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class RecipePictureRenditionConfiguration : IEntityTypeConfiguration<RecipePictureRendition>
{
    public void Configure(EntityTypeBuilder<RecipePictureRendition> builder)
    {
        builder.ToTable("RecipePictureRenditions");

        // Media's rendition id is the key: the URL a page writes is built from it, so the two services name the
        // same picture by the same id.
        builder.HasKey(rendition => rendition.Id);
        builder.Property(rendition => rendition.Id).ValueGeneratedNever();

        builder.Property(rendition => rendition.Format).IsRequired().HasMaxLength(RecipeLengths.Code);
        builder.Property(rendition => rendition.MediaType).IsRequired().HasMaxLength(RecipeLengths.Code);
        builder.Property(rendition => rendition.Width).IsRequired();
        builder.Property(rendition => rendition.Height).IsRequired();

        // One rendition per format and width of a picture: a re-delivery of the event writes the same set.
        builder.HasIndex(rendition => new { rendition.AssetId, rendition.Format, rendition.Width }).IsUnique()
            .HasDatabaseName("UX_RecipePictureRenditions_Asset_Format_Width");
    }
}

internal sealed class RecipeAccountErasureConfiguration : IEntityTypeConfiguration<RecipeAccountErasure>
{
    public void Configure(EntityTypeBuilder<RecipeAccountErasure> builder)
    {
        builder.ToTable("RecipeAccountErasures");
        builder.HasKey(erasure => erasure.AccountId);
        builder.Property(erasure => erasure.AccountId).ValueGeneratedNever();
        builder.Property(erasure => erasure.ErasedAt).IsRequired();
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.Community.Domain.Managers.Moderation;

namespace PantryCooks.Community.Domain.Managers.MadeIts;

internal sealed class RecipeMadeItConfiguration : IEntityTypeConfiguration<RecipeMadeIt>
{
    public void Configure(EntityTypeBuilder<RecipeMadeIt> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("RecipeMadeIts");
        builder.HasKey(madeIt => madeIt.Id);
        builder.Property(madeIt => madeIt.Id).ValueGeneratedNever();

        builder.Property(madeIt => madeIt.ContentState).IsRequired().HasMaxLength(ModerationLengths.Code);
        builder.Property(madeIt => madeIt.Note).HasMaxLength(MadeItLengths.Note);
        builder.Property(madeIt => madeIt.PublishedNote).HasMaxLength(MadeItLengths.Note);

        // The moderator's words, bounded as the queue's reason is: the same sentence is written to both, and one the
        // queue would refuse must not be accepted here (RP.3.1, RP.3.2).
        builder.Property(madeIt => madeIt.ContentReason).HasMaxLength(ModerationLengths.Reason);
        builder.Property(madeIt => madeIt.Version).IsConcurrencyToken();

        // One check-in per account per recipe per day, enforced by the database: two requests racing to check in on
        // the same day collide here rather than making a second row, and the loser is retried as the replace it
        // always was. Filtered to a row that still has an author, because an account's erasure clears the key and
        // keeps the row (AccountErasure.Anonymize) — several anonymised check-ins of one recipe on one day are the
        // ordinary end state.
        builder.HasIndex(madeIt => new { madeIt.RecipeId, madeIt.AuthorAccountId, madeIt.MadeOn })
            .IsUnique()
            .HasFilter("[AuthorAccountId] IS NOT NULL")
            .HasDatabaseName("UX_RecipeMadeIts_RecipeAccountDay");

        // The gallery: one recipe's published check-ins, most recently published first.
        builder.HasIndex(madeIt => new { madeIt.RecipeId, madeIt.PublishedAt, madeIt.Id })
            .HasDatabaseName("IX_RecipeMadeIts_Recipe");

        // An account's erasure finds everything it made, and the daily allowance counts its own rows.
        builder.HasIndex(madeIt => new { madeIt.AuthorAccountId, madeIt.UpdatedAt })
            .HasDatabaseName("IX_RecipeMadeIts_Author");

        builder.HasMany(madeIt => madeIt.Photos)
            .WithOne(photo => photo.MadeIt!)
            .HasForeignKey(photo => photo.MadeItId)

            // A photograph can never outlive the check-in it is on, which the database does rather than the code
            // above it (PC-118's rule).
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class RecipeMadeItPhotoConfiguration : IEntityTypeConfiguration<RecipeMadeItPhoto>
{
    public void Configure(EntityTypeBuilder<RecipeMadeItPhoto> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("RecipeMadeItPhotos");
        builder.HasKey(photo => photo.Id);
        builder.Property(photo => photo.Id).ValueGeneratedNever();

        // One check-in never shows the same photograph twice, whatever a request sends.
        builder.HasIndex(photo => new { photo.MadeItId, photo.AssetId })
            .IsUnique()
            .HasDatabaseName("UX_RecipeMadeItPhotos_MadeItAsset");

        // The erasure finds every check-in showing a picture that is going.
        builder.HasIndex(photo => photo.AssetId).HasDatabaseName("IX_RecipeMadeItPhotos_Asset");
    }
}

internal sealed class CommunityPictureConfiguration : IEntityTypeConfiguration<CommunityPicture>
{
    public void Configure(EntityTypeBuilder<CommunityPicture> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("Pictures");
        builder.HasKey(picture => picture.AssetId);
        builder.Property(picture => picture.AssetId).ValueGeneratedNever();

        builder.Property(picture => picture.Purpose).IsRequired().HasMaxLength(ModerationLengths.Code);
        builder.Property(picture => picture.AltText).HasMaxLength(MediaFacts.AltText);
        builder.Property(picture => picture.RightsHolder).HasMaxLength(MediaFacts.Credit);
        builder.Property(picture => picture.Attribution).HasMaxLength(MediaFacts.Credit);

        // The erasure sweeps by owner, and a check-in's write asks who uploaded each named asset (PC-310's rule).
        builder.HasIndex(picture => picture.OwnerAccountId).HasDatabaseName("IX_Pictures_Owner");

        builder.HasMany(picture => picture.Renditions)
            .WithOne(rendition => rendition.Picture!)
            .HasForeignKey(rendition => rendition.AssetId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CommunityPictureRenditionConfiguration : IEntityTypeConfiguration<CommunityPictureRendition>
{
    public void Configure(EntityTypeBuilder<CommunityPictureRendition> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("PictureRenditions");
        builder.HasKey(rendition => rendition.Id);
        builder.Property(rendition => rendition.Id).ValueGeneratedNever();

        builder.Property(rendition => rendition.Format).IsRequired().HasMaxLength(ModerationLengths.Code);
        builder.Property(rendition => rendition.MediaType).IsRequired().HasMaxLength(ModerationLengths.Code);

        builder.HasIndex(rendition => new { rendition.AssetId, rendition.Width })
            .HasDatabaseName("IX_PictureRenditions_Asset");
    }
}

internal sealed class CommunityAccountErasureConfiguration : IEntityTypeConfiguration<CommunityAccountErasure>
{
    public void Configure(EntityTypeBuilder<CommunityAccountErasure> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("AccountErasures");
        builder.HasKey(erasure => erasure.AccountId);
        builder.Property(erasure => erasure.AccountId).ValueGeneratedNever();
    }
}

/// <summary>
/// The lengths Media's own facts are bounded by, as Community's projection stores them (CM-04, RP.3.8). The same
/// numbers Media's own columns use (<c>MediaAssetConfiguration</c>), so nothing Media publishes is cut here; a
/// format and a media type are codes and take <see cref="ModerationLengths.Code"/>, which is the same 40.
/// </summary>
internal static class MediaFacts
{
    public const int AltText = 500;

    public const int Credit = 200;
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace PantryCooks.Media.Domain.Managers.Assets;

internal sealed class MediaAssetConfiguration : IEntityTypeConfiguration<MediaAsset>
{
    /// <summary>A checksum is 64 hex characters; the words a page shows are bounded so no row is unbounded.</summary>
    public const int ChecksumLength = 64;

    public const int AltTextMaxLength = 500;

    public const int CreditMaxLength = 200;

    public const int CodeMaxLength = 40;

    public const int ObjectKeyMaxLength = 200;

    public void Configure(EntityTypeBuilder<MediaAsset> builder)
    {
        builder.ToTable("MediaAssets");
        builder.HasKey(asset => asset.Id);
        builder.Property(asset => asset.Id).ValueGeneratedNever();

        // The author key of published content, required and indexed (.claude/rules/tenancy.md, "Persistence").
        builder.Property(asset => asset.OwnerAccountId).IsRequired();
        builder.Property(asset => asset.Purpose).IsRequired().HasMaxLength(CodeMaxLength);
        builder.Property(asset => asset.SourceType).IsRequired().HasMaxLength(CodeMaxLength);
        builder.Property(asset => asset.Status).IsRequired().HasMaxLength(CodeMaxLength);
        builder.Property(asset => asset.RejectionReason).HasMaxLength(CodeMaxLength);
        builder.Property(asset => asset.AltText).HasMaxLength(AltTextMaxLength);
        builder.Property(asset => asset.RightsHolder).HasMaxLength(CreditMaxLength);
        builder.Property(asset => asset.Attribution).HasMaxLength(CreditMaxLength);
        builder.Property(asset => asset.CreatedAt).IsRequired();
        builder.Property(asset => asset.UpdatedAt).IsRequired();
        builder.Property(asset => asset.Version).IsConcurrencyToken();

        // An owner's own library, newest first.
        builder.HasIndex(asset => new { asset.OwnerAccountId, asset.CreatedAt })
            .HasDatabaseName("IX_MediaAssets_Owner_CreatedAt");

        // What the pipeline still owes: the worker's recovery path reads it.
        builder.HasIndex(asset => new { asset.Status, asset.CreatedAt })
            .HasDatabaseName("IX_MediaAssets_Status_CreatedAt");

        builder.HasOne<MediaAsset>().WithMany()
            .HasForeignKey(asset => asset.ParentAssetId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(asset => asset.Versions).WithOne()
            .HasForeignKey(version => version.AssetId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class MediaAssetVersionConfiguration : IEntityTypeConfiguration<MediaAssetVersion>
{
    public void Configure(EntityTypeBuilder<MediaAssetVersion> builder)
    {
        builder.ToTable("MediaAssetVersions");
        builder.HasKey(version => version.Id);
        builder.Property(version => version.Id).ValueGeneratedNever();

        builder.Property(version => version.Number).IsRequired();
        builder.Property(version => version.ObjectKey).IsRequired().HasMaxLength(MediaAssetConfiguration.ObjectKeyMaxLength);
        builder.Property(version => version.Format).IsRequired().HasMaxLength(MediaAssetConfiguration.CodeMaxLength);
        builder.Property(version => version.MediaType).IsRequired().HasMaxLength(MediaAssetConfiguration.CodeMaxLength);
        builder.Property(version => version.Checksum).IsRequired().IsFixedLength().HasMaxLength(MediaAssetConfiguration.ChecksumLength);
        builder.Property(version => version.ScannedBy).IsRequired().HasMaxLength(MediaAssetConfiguration.CodeMaxLength);
        builder.Property(version => version.CreatedAt).IsRequired();
        builder.Property(version => version.ScannedAt).IsRequired();

        builder.HasIndex(version => new { version.AssetId, version.Number }).IsUnique()
            .HasDatabaseName("UX_MediaAssetVersions_Asset_Number");

        // The same bytes from the same account are the same version, so a retried upload creates nothing new. The
        // owner is part of the key: two accounts uploading one photograph each own their own copy, and neither
        // learns that the other has it.
        builder.HasIndex(version => version.Checksum).HasDatabaseName("IX_MediaAssetVersions_Checksum");

        builder.HasMany(version => version.Renditions).WithOne()
            .HasForeignKey(rendition => rendition.AssetVersionId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class MediaRenditionConfiguration : IEntityTypeConfiguration<MediaRendition>
{
    public void Configure(EntityTypeBuilder<MediaRendition> builder)
    {
        builder.ToTable("MediaRenditions");
        builder.HasKey(rendition => rendition.Id);
        builder.Property(rendition => rendition.Id).ValueGeneratedNever();

        builder.Property(rendition => rendition.Format).IsRequired().HasMaxLength(MediaAssetConfiguration.CodeMaxLength);
        builder.Property(rendition => rendition.MediaType).IsRequired().HasMaxLength(MediaAssetConfiguration.CodeMaxLength);
        builder.Property(rendition => rendition.ObjectKey).IsRequired().HasMaxLength(MediaAssetConfiguration.ObjectKeyMaxLength);
        builder.Property(rendition => rendition.AssetId).IsRequired();
        builder.Property(rendition => rendition.CreatedAt).IsRequired();

        // One rendition per format and width of a version: what makes the worker's second run write nothing.
        builder.HasIndex(rendition => new { rendition.AssetVersionId, rendition.Format, rendition.Width }).IsUnique()
            .HasDatabaseName("UX_MediaRenditions_Version_Format_Width");

        // A rendition is served by its own id, authorised by the asset it belongs to, in one read.
        builder.HasIndex(rendition => rendition.AssetId).HasDatabaseName("IX_MediaRenditions_Asset");
    }
}

internal sealed class MediaAccountErasureConfiguration : IEntityTypeConfiguration<MediaAccountErasure>
{
    public void Configure(EntityTypeBuilder<MediaAccountErasure> builder)
    {
        builder.ToTable("MediaAccountErasures");
        builder.HasKey(erasure => erasure.AccountId);
        builder.Property(erasure => erasure.AccountId).ValueGeneratedNever();
        builder.Property(erasure => erasure.ErasedAt).IsRequired();
    }
}

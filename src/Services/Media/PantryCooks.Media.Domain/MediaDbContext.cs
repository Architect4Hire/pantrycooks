using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.Media.Domain.Managers.Assets;

namespace PantryCooks.Media.Domain;

/// <summary>
/// The Media service's context, in the <c>media</c> schema (RP.1.1): assets, the uploaded versions of each, and the
/// responsive renditions made from them, beside the outbox, inbox, idempotency and analytics tables every service
/// has.
/// </summary>
/// <remarks>
/// <para>
/// No byte of a picture is in here. The bytes are in private object storage under keys made from these rows' ids
/// (<c>Managers/Storage/ObjectKeyGrammar</c>), and a column holding image data would make every query a transfer of
/// megabytes.
/// </para>
/// <para>
/// An asset is published content with an author, not an account-owned row
/// (<c>.claude/rules/tenancy.md</c>, "Data zones"): a ready rendition is what an anonymous visitor's recipe page is
/// served, so there is no global account filter that would hide it from every public read. What stands in for the
/// filter is that every read goes through <c>MediaRepository</c>, which takes either an owner or nothing and, given
/// nothing, returns only what is ready. <c>IsolationTests</c> holds it to that with two accounts.
/// </para>
/// <para>
/// Every table it maps is listed in <see cref="Managers.DataRights.MediaAccountData.Tables"/> with what an account's
/// deletion does to it (RP.0.8); the guard tests fail on a table that is not.
/// </para>
/// </remarks>
public sealed class MediaDbContext(DbContextOptions<MediaDbContext> options) : ServiceDbContext(options)
{
    public const string SchemaName = "media";

    public override string Schema => SchemaName;

    internal DbSet<MediaAsset> MediaAssets => Set<MediaAsset>();

    internal DbSet<MediaAssetVersion> MediaAssetVersions => Set<MediaAssetVersion>();

    internal DbSet<MediaRendition> MediaRenditions => Set<MediaRendition>();

    /// <summary>Which accounts have been erased, so nothing of theirs is written after the fact (PC-53).</summary>
    internal DbSet<MediaAccountErasure> MediaAccountErasures => Set<MediaAccountErasure>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfiguration(new MediaAssetConfiguration());
        modelBuilder.ApplyConfiguration(new MediaAssetVersionConfiguration());
        modelBuilder.ApplyConfiguration(new MediaRenditionConfiguration());
        modelBuilder.ApplyConfiguration(new MediaAccountErasureConfiguration());
    }
}

/// <summary>For <c>dotnet ef migrations add</c>: SQL Server, no connection, history in the schema.</summary>
internal sealed class MediaDesignTimeFactory : ServiceDesignTimeDbContextFactory<MediaDbContext>;

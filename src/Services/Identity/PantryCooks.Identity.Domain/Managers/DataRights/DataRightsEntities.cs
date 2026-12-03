using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.Identity.Domain.Managers.Accounts;

namespace PantryCooks.Identity.Domain.Managers.DataRights;

/// <summary>
/// One data export an account asked for (RP.0.8, AC-05): the operation the export routes answer for. It holds no copy
/// of the data — the archive is built from what the account holds when it is downloaded — only when it was asked for
/// and until when it may be downloaded.
/// </summary>
public sealed class DataExport : IAccountOwned
{
    public Guid Id { get; set; }

    public Guid AccountId { get; set; }

    public DateTimeOffset RequestedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }
}

/// <summary>
/// That an account was erased, and when (RP.0.8): the tombstone deletion leaves. It holds the opaque account id and two
/// instants, nothing personal. It is what a later service's <c>AccountDataErased</c> answer is matched to, and what
/// shows the erasure was done.
/// </summary>
public sealed class AccountDeletion
{
    public Guid AccountId { get; set; }

    public DateTimeOffset RequestedAt { get; set; }

    /// <summary>
    /// When every service holding the account's data had erased it. Today Identity is the only one, so it is set in
    /// the same transaction; a service that joins the workflow leaves it null until it answers.
    /// </summary>
    public DateTimeOffset? CompletedAt { get; set; }
}

internal sealed class DataExportConfiguration : IEntityTypeConfiguration<DataExport>
{
    public void Configure(EntityTypeBuilder<DataExport> builder)
    {
        builder.ToTable("DataExports");
        builder.HasKey(export => export.Id);
        builder.Property(export => export.Id).ValueGeneratedNever();
        builder.HasOne<Account>().WithMany().HasForeignKey(export => export.AccountId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(export => new { export.AccountId, export.RequestedAt }).HasDatabaseName("IX_DataExports_Account_RequestedAt");
        builder.Property(export => export.RequestedAt).IsRequired();
        builder.Property(export => export.ExpiresAt).IsRequired();
    }
}

internal sealed class AccountDeletionConfiguration : IEntityTypeConfiguration<AccountDeletion>
{
    public void Configure(EntityTypeBuilder<AccountDeletion> builder)
    {
        // No key to Accounts: the row outlives the account it is about.
        builder.ToTable("AccountDeletions");
        builder.HasKey(deletion => deletion.AccountId);
        builder.Property(deletion => deletion.AccountId).ValueGeneratedNever();
        builder.Property(deletion => deletion.RequestedAt).IsRequired();
    }
}

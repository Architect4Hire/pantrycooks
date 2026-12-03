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
    /// When every service holding the account's data had erased it (PC-53). Identity erases its own rows at once —
    /// the person's sign-in and address are gone the moment they ask — and leaves this null until every service in
    /// <c>AccountDeletionParticipants.All</c> has published its <c>AccountDataErased</c>.
    /// </summary>
    public DateTimeOffset? CompletedAt { get; set; }
}

/// <summary>
/// That one service has erased everything it held about a deleted account (PC-53). One row per service per deletion,
/// written when its <c>AccountDataErased</c> arrives; when every participant has a row, the deletion is complete.
/// </summary>
/// <remarks>
/// It holds the opaque account id, a service's name and an instant: nothing personal, and nothing that outlives its
/// usefulness beyond saying the erasure was done.
/// </remarks>
public sealed class AccountDeletionAcknowledgement
{
    public Guid AccountId { get; set; }

    /// <summary>The service that answered, lower case, as <c>AccountDeletionParticipants</c> names it.</summary>
    public string Service { get; set; } = string.Empty;

    public DateTimeOffset AcknowledgedAt { get; set; }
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

internal sealed class AccountDeletionAcknowledgementConfiguration : IEntityTypeConfiguration<AccountDeletionAcknowledgement>
{
    /// <summary>A service's name: the same length its token audience is held to.</summary>
    public const int ServiceNameMaxLength = 40;

    public void Configure(EntityTypeBuilder<AccountDeletionAcknowledgement> builder)
    {
        // No key to Accounts either: the account is gone before any answer arrives.
        builder.ToTable("AccountDeletionAcknowledgements");
        builder.HasKey(answer => new { answer.AccountId, answer.Service });
        builder.Property(answer => answer.Service).HasMaxLength(ServiceNameMaxLength);
        builder.Property(answer => answer.AcknowledgedAt).IsRequired();
    }
}

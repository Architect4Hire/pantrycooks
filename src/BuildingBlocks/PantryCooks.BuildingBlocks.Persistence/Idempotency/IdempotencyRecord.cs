using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.BuildingBlocks.Idempotency;

namespace PantryCooks.BuildingBlocks.Persistence.Idempotency;

/// <summary>
/// The committed outcome of one idempotent command, scoped to an account, a household (or none) and an operation.
/// Stores an HMAC fingerprint of the request — never the request — and the successful result as JSON.
/// </summary>
/// <remarks>
/// Account-scoped by construction: the scope is the key, and its account comes from the session, never from the
/// request. A replay for another account finds nothing.
/// </remarks>
internal sealed class IdempotencyRecord
{
    public Guid Id { get; set; }

    public string AccountId { get; set; } = string.Empty;

    /// <summary>The household scope; <see cref="IdempotencyPolicy.NoHousehold"/> for an account command.</summary>
    public Guid HouseholdId { get; set; }

    public string Operation { get; set; } = string.Empty;

    public string Key { get; set; } = string.Empty;

    /// <summary>HMAC-SHA256 of the operation and its canonical fingerprint.</summary>
    public byte[] FingerprintHash { get; set; } = [];

    public string ResultJson { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }
}

internal sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("IdempotencyRecords");
        builder.HasKey(record => record.Id);

        builder.Property(record => record.AccountId).IsRequired().HasMaxLength(IdempotencyPolicy.AccountIdMaxLength);
        builder.Property(record => record.Operation).IsRequired().HasMaxLength(IdempotencyPolicy.OperationMaxLength);
        builder.Property(record => record.Key).IsRequired().HasMaxLength(IdempotencyPolicy.KeyMaxLength);
        builder.Property(record => record.FingerprintHash).IsRequired().HasMaxLength(32).IsFixedLength();
        builder.Property(record => record.ResultJson).IsRequired();

        // The scope is never a bare key. A concurrent insert of the same scope waits on this index until the first
        // transaction commits, which is what serializes duplicate requests.
        builder.HasIndex(record => new { record.AccountId, record.HouseholdId, record.Operation, record.Key })
            .IsUnique()
            .HasDatabaseName("UX_IdempotencyRecords_Scope");

        builder.HasIndex(record => record.ExpiresAt).HasDatabaseName("IX_IdempotencyRecords_ExpiresAt");
    }
}

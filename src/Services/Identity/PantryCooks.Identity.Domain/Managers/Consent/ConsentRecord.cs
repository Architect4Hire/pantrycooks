using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.Identity.Domain.Managers.Accounts;

namespace PantryCooks.Identity.Domain.Managers.Consent;

/// <summary>
/// One consent decision an account made (RP.0.8, NF-09): append-only, so the record shows what the person agreed to,
/// under which wording, when and where. The current answer for a purpose is its latest row; a row made under an older
/// <see cref="Version"/> of the purpose's wording no longer counts.
/// </summary>
public sealed class ConsentRecord : IAccountOwned
{
    /// <summary>Ascending in the order decisions were recorded, so "latest" never depends on two clocks agreeing.</summary>
    public long Id { get; set; }

    public Guid AccountId { get; set; }

    /// <summary>A key from <see cref="ConsentPurposes.All"/>.</summary>
    public string Purpose { get; set; } = string.Empty;

    /// <summary>The version of the purpose's wording the person was shown.</summary>
    public int Version { get; set; }

    public bool Granted { get; set; }

    /// <summary>Where the decision was made: a key from <see cref="ConsentPurposes.Sources"/>.</summary>
    public string Source { get; set; } = string.Empty;

    public DateTimeOffset RecordedAt { get; set; }
}

internal sealed class ConsentRecordConfiguration : IEntityTypeConfiguration<ConsentRecord>
{
    public void Configure(EntityTypeBuilder<ConsentRecord> builder)
    {
        builder.ToTable("ConsentRecords");
        builder.HasKey(record => record.Id);
        builder.Property(record => record.Id).ValueGeneratedOnAdd();

        // Erased with the account (RP.0.8): the erasure deletes these rows itself, and the key makes sure no row
        // outlives its account whatever path deletes the account.
        builder.HasOne<Account>().WithMany().HasForeignKey(record => record.AccountId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(record => new { record.AccountId, record.Purpose, record.Id }).HasDatabaseName("IX_ConsentRecords_Account_Purpose");

        builder.Property(record => record.Purpose).HasMaxLength(ConsentPurposes.KeyMaxLength).IsRequired();
        builder.Property(record => record.Source).HasMaxLength(ConsentPurposes.KeyMaxLength).IsRequired();
        builder.Property(record => record.RecordedAt).IsRequired();
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace PantryCooks.Ai.Domain.Managers.Metering;

internal sealed class AiAllowanceConfiguration : IEntityTypeConfiguration<AiAllowance>
{
    public void Configure(EntityTypeBuilder<AiAllowance> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("AiAllowances");

        // The account is the key: one row per account, and no second row to disagree with the first.
        builder.HasKey(allowance => allowance.AccountId);
        builder.Property(allowance => allowance.AccountId).ValueGeneratedNever();

        builder.Property(allowance => allowance.Allowance).HasPrecision(18, 4);
        builder.Property(allowance => allowance.TimeZoneId).HasMaxLength(AiLengths.TimeZoneId);
        builder.Property(allowance => allowance.Version).IsConcurrencyToken();
    }
}

internal sealed class AiAllowancePeriodConfiguration : IEntityTypeConfiguration<AiAllowancePeriod>
{
    public void Configure(EntityTypeBuilder<AiAllowancePeriod> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("AiAllowancePeriods");
        builder.HasKey(period => period.Id);
        builder.Property(period => period.Id).ValueGeneratedNever();

        builder.Property(period => period.Allowance).HasPrecision(18, 4);
        builder.Property(period => period.Held).HasPrecision(18, 4);
        builder.Property(period => period.Spent).HasPrecision(18, 4);
        builder.Property(period => period.Version).IsConcurrencyToken();

        // One period per account per start. The database is what makes opening a period idempotent: two runs
        // admitting at the same instant cannot open two periods for one account and each spend a whole allowance.
        builder.HasIndex(period => new { period.AccountId, period.StartsAt })
            .IsUnique()
            .HasDatabaseName("UX_AiAllowancePeriods_AccountPeriod");
    }
}

internal sealed class AiHoldConfiguration : IEntityTypeConfiguration<AiHold>
{
    public void Configure(EntityTypeBuilder<AiHold> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("AiHolds");
        builder.HasKey(hold => hold.Id);
        builder.Property(hold => hold.Id).ValueGeneratedNever();

        builder.Property(hold => hold.Estimate).HasPrecision(18, 4);
        builder.Property(hold => hold.Settled).HasPrecision(18, 4);
        builder.Property(hold => hold.Version).IsConcurrencyToken();

        // One hold per task, in the database rather than only in the code above it: a replayed admission finds the
        // hold it already took instead of reserving a second time against the same allowance.
        builder.HasIndex(hold => hold.TaskId).IsUnique().HasDatabaseName("UX_AiHolds_Task");

        // What the expiry sweep reads: the holds still standing, oldest deadline first.
        builder.HasIndex(hold => new { hold.Status, hold.ExpiresAt }).HasDatabaseName("IX_AiHolds_Standing");

        builder.HasIndex(hold => hold.AccountId).HasDatabaseName("IX_AiHolds_Account");
    }
}

internal sealed class AiCallRecordConfiguration : IEntityTypeConfiguration<AiCallRecord>
{
    public void Configure(EntityTypeBuilder<AiCallRecord> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("AiCallRecords");
        builder.HasKey(record => record.Id);
        builder.Property(record => record.Id).ValueGeneratedNever();

        builder.Property(record => record.ProviderName).IsRequired().HasMaxLength(AiLengths.Code);
        builder.Property(record => record.ModelName).IsRequired().HasMaxLength(AiLengths.ModelName);
        builder.Property(record => record.ModelDeployment).HasMaxLength(AiLengths.ModelName);
        builder.Property(record => record.PromptTemplateId).IsRequired().HasMaxLength(AiLengths.TemplateId);
        builder.Property(record => record.PromptTemplateVersion).IsRequired().HasMaxLength(AiLengths.TemplateVersion);
        builder.Property(record => record.PromptBodyChecksum).IsRequired().HasMaxLength(AiLengths.Checksum);
        builder.Property(record => record.Charged).HasPrecision(18, 4);

        // Bounded, and bounded for a reason: a provider's own words can be long, and a column that would hold one is
        // a column a payload fits in. What is stored here is this service's sanitized summary.
        builder.Property(record => record.FailureSummary).HasMaxLength(AiLengths.Summary);

        // One task's attempts, in order.
        builder.HasIndex(record => new { record.TaskId, record.AttemptNumber })
            .IsUnique()
            .HasDatabaseName("UX_AiCallRecords_Attempt");

        builder.HasIndex(record => record.AccountId).HasDatabaseName("IX_AiCallRecords_Account");
    }
}

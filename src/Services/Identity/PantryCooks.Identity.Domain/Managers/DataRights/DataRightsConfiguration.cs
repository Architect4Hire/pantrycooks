using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.Identity.Domain.Managers.Accounts;

namespace PantryCooks.Identity.Domain.Managers.DataRights;

/// <summary>
/// <c>identity.AccountConsentDecisions</c>: append-only, read latest-per-purpose, keyed by the account.
/// </summary>
internal sealed class ConsentDecisionConfiguration : IEntityTypeConfiguration<AccountConsentDecision>
{
    public void Configure(EntityTypeBuilder<AccountConsentDecision> builder)
    {
        builder.ToTable("AccountConsentDecisions");
        builder.HasKey(decision => decision.DecisionId);
        builder.Property(decision => decision.DecisionId).ValueGeneratedNever();

        builder.HasOne<Account>()
            .WithMany()
            .HasForeignKey(decision => decision.AccountId)
            .OnDelete(DeleteBehavior.Cascade);

        // The one read this table has: the account's latest decision about one purpose.
        builder.HasIndex(decision => new { decision.AccountId, decision.Purpose, decision.DecidedAt })
            .IsDescending(false, false, true);

        // The wire spelling is the stored spelling. A value outside the list is a row someone else wrote: it
        // throws rather than reading as the first option, which would turn a refusal into consent.
        builder.Property(decision => decision.Purpose)
            .HasConversion(
                purpose => ConsentVocabulary.Wire(purpose),
                value => ConsentVocabulary.RequirePurpose(value))
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(decision => decision.Source)
            .HasConversion(
                source => ConsentVocabulary.Wire(source),
                value => ConsentVocabulary.RequireSource(value))
            .HasMaxLength(16)
            .IsRequired();

        builder.Property(decision => decision.Granted).IsRequired();
        builder.Property(decision => decision.DecidedAt).IsRequired();
        builder.Property(decision => decision.PolicyVersion).IsRequired();
    }
}

/// <summary>
/// <c>identity.AccountExports</c>: one row per request, keyed by the account, holding no archive bytes.
/// </summary>
internal sealed class AccountExportConfiguration : IEntityTypeConfiguration<AccountExport>
{
    public void Configure(EntityTypeBuilder<AccountExport> builder)
    {
        builder.ToTable("AccountExports");
        builder.HasKey(export => export.ExportId);
        builder.Property(export => export.ExportId).ValueGeneratedNever();

        builder.HasOne<Account>()
            .WithMany()
            .HasForeignKey(export => export.AccountId)
            .OnDelete(DeleteBehavior.Cascade);

        // Both reads: the account's recent requests, for its own daily cap, and one export by id and owner.
        builder.HasIndex(export => new { export.AccountId, export.RequestedAt }).IsDescending(false, true);

        builder.Property(export => export.RequestedAt).IsRequired();
        builder.Property(export => export.ReadyAt).IsRequired();
        builder.Property(export => export.ExpiresAt).IsRequired();
        builder.Property(export => export.Downloads).IsRequired();
    }
}

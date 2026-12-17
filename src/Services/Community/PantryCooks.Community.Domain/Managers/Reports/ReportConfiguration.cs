using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace PantryCooks.Community.Domain.Managers.Reports;

internal sealed class ContentReportConfiguration : IEntityTypeConfiguration<ContentReport>
{
    public void Configure(EntityTypeBuilder<ContentReport> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("ContentReports");
        builder.HasKey(report => report.Id);
        builder.Property(report => report.Id).ValueGeneratedNever();

        builder.Property(report => report.SubjectKind).IsRequired().HasMaxLength(ReportLengths.Code);
        builder.Property(report => report.Category).IsRequired().HasMaxLength(ReportLengths.Code);
        builder.Property(report => report.Note).HasMaxLength(ReportLengths.Note);

        // One report per account per thing, in the database. Pressing the button again replaces what was said
        // rather than making a second row, so the figure a moderator reads is how many people objected and no
        // account can flood the queue on its own.
        builder.HasIndex(report => new { report.ReporterAccountId, report.SubjectKind, report.SubjectId })
            .IsUnique()
            .HasDatabaseName("UX_ContentReports_Reporter_Subject");

        // What the moderators' detail read seeks on: every report about one thing, newest first.
        builder.HasIndex(report => new { report.SubjectKind, report.SubjectId, report.ReportedAt })
            .HasDatabaseName("IX_ContentReports_Subject");

        // The daily allowance counts an account's own reports in a rolling day, its own list reads them newest
        // first, and the erasure finds them all.
        builder.HasIndex(report => new { report.ReporterAccountId, report.ReportedAt })
            .HasDatabaseName("IX_ContentReports_Reporter");
    }
}

internal sealed class AccountBlockConfiguration : IEntityTypeConfiguration<AccountBlock>
{
    public void Configure(EntityTypeBuilder<AccountBlock> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("AccountBlocks");

        // The pair is the row: blocking twice is the same block, which the key says rather than the code above it.
        builder.HasKey(block => new { block.BlockerAccountId, block.BlockedAccountId });

        // The blocker's own list, newest first, and what the filter on every public read seeks on.
        builder.HasIndex(block => new { block.BlockerAccountId, block.BlockedAt })
            .HasDatabaseName("IX_AccountBlocks_Blocker");

        // The other direction: a blocked account must not be shown the blocker's content either, and the erasure
        // finds the rows naming a deleted account whichever side it is on.
        builder.HasIndex(block => block.BlockedAccountId).HasDatabaseName("IX_AccountBlocks_Blocked");
    }
}

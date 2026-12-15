using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace PantryCooks.Community.Domain.Managers.Moderation;

internal sealed class ModerationItemConfiguration : IEntityTypeConfiguration<ModerationItem>
{
    public void Configure(EntityTypeBuilder<ModerationItem> builder)
    {
        builder.ToTable("ModerationItems");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).ValueGeneratedNever();

        builder.Property(item => item.Kind).IsRequired().HasMaxLength(ModerationLengths.Code);
        builder.Property(item => item.SubjectService).IsRequired().HasMaxLength(ModerationLengths.Code);
        builder.Property(item => item.State).IsRequired().HasMaxLength(ModerationLengths.Code);
        builder.Property(item => item.Decision).HasMaxLength(ModerationLengths.Code);
        builder.Property(item => item.Title).IsRequired().HasMaxLength(ModerationLengths.Title);
        builder.Property(item => item.Reason).HasMaxLength(ModerationLengths.Reason);
        builder.Property(item => item.Version).IsConcurrencyToken();

        // One item per version of one thing. The database is what makes intake idempotent: two deliveries of the
        // same submission, or two producers racing, cannot put the same recipe in the queue twice.
        builder.HasIndex(item => new { item.SubjectService, item.SubjectId, item.SubjectVersion })
            .IsUnique()
            .HasDatabaseName("UX_ModerationItems_Subject");

        // The queue itself: what is waiting, oldest first. The state leads, because every page asks for one.
        builder.HasIndex(item => new { item.State, item.QueuedAt, item.Id })
            .HasDatabaseName("IX_ModerationItems_Queue");

        // An account's erasure finds what it wrote and what it decided.
        builder.HasIndex(item => item.AuthorAccountId).HasDatabaseName("IX_ModerationItems_Author");
        builder.HasIndex(item => item.DecidedByAccountId).HasDatabaseName("IX_ModerationItems_Decider");

        builder.HasMany(item => item.Decisions).WithOne()
            .HasForeignKey(decision => decision.ItemId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(item => item.NormalizedTitle).IsRequired().HasMaxLength(ModerationLengths.NormalizedTitle);

        // What the duplicate match seeks on. Not unique: two authors submitting one title is exactly what it finds,
        // and the row that finds it is kept.
        builder.HasIndex(item => item.NormalizedTitle).HasDatabaseName("IX_ModerationItems_NormalizedTitle");

        // One reading per item, and it goes when the item does.
        builder.HasOne(item => item.Score).WithOne()
            .HasForeignKey<ModerationScore>(score => score.ItemId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ModerationDecisionConfiguration : IEntityTypeConfiguration<ModerationDecisionRow>
{
    public void Configure(EntityTypeBuilder<ModerationDecisionRow> builder)
    {
        builder.ToTable("ModerationDecisions");
        builder.HasKey(decision => decision.Id);
        builder.Property(decision => decision.Id).ValueGeneratedNever();

        builder.Property(decision => decision.Decision).IsRequired().HasMaxLength(ModerationLengths.Code);
        builder.Property(decision => decision.Reason).HasMaxLength(ModerationLengths.Reason);

        // One item's history, oldest first.
        builder.HasIndex(decision => new { decision.ItemId, decision.DecidedAt })
            .HasDatabaseName("IX_ModerationDecisions_Item");

        builder.HasIndex(decision => decision.DecidedByAccountId).HasDatabaseName("IX_ModerationDecisions_Decider");
    }
}

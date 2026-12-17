using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace PantryCooks.Editorial.Domain.Managers.Workflow;

internal sealed class EditorialItemConfiguration : IEntityTypeConfiguration<EditorialItem>
{
    public void Configure(EntityTypeBuilder<EditorialItem> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("EditorialItems");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).ValueGeneratedNever();

        builder.Property(item => item.Kind).IsRequired().HasMaxLength(EditorialLengths.Code);
        builder.Property(item => item.State).IsRequired().HasMaxLength(EditorialLengths.Code);
        builder.Property(item => item.Title).IsRequired().HasMaxLength(EditorialLengths.Title);
        builder.Property(item => item.Slug).IsRequired().HasMaxLength(EditorialLengths.Slug);
        builder.Property(item => item.Summary).HasMaxLength(EditorialLengths.Summary);
        builder.Property(item => item.ReviewNote).HasMaxLength(EditorialLengths.Note);

        // The version is a concurrency token, so the database settles the race and not the code above it: every
        // UPDATE carries `WHERE Version = <what the caller read>`, and the loser writes nothing. Reading the version
        // and comparing it in memory would leave two editors both acting on version 3 — both committing, and both
        // audit rows claiming a transition from the same state — because a transaction under READ COMMITTED does not
        // hold a row it has only read.
        builder.Property(item => item.Version).IsConcurrencyToken();

        // One slug per kind, in the database rather than only in the code above it: two articles cannot share a URL,
        // and an article and a hub may, because their pages are read at different prefixes.
        builder.HasIndex(item => new { item.Kind, item.Slug })
            .IsUnique()
            .HasDatabaseName("UX_EditorialItems_Kind_Slug");

        // The desk's own page: one state, or one kind, newest first.
        builder.HasIndex(item => new { item.State, item.UpdatedAt })
            .HasDatabaseName("IX_EditorialItems_State");
        builder.HasIndex(item => new { item.Kind, item.UpdatedAt })
            .HasDatabaseName("IX_EditorialItems_Kind");

        // What the Worker's sweep seeks on: the pieces whose instant has come. The state leads, because every other
        // state leaves ScheduledFor null and a sweep must not scan the archive.
        builder.HasIndex(item => new { item.State, item.ScheduledFor })
            .HasDatabaseName("IX_EditorialItems_Scheduled");

        // A writer's own pieces, and what the erasure finds.
        builder.HasIndex(item => new { item.WriterAccountId, item.UpdatedAt })
            .HasDatabaseName("IX_EditorialItems_Writer");
    }
}

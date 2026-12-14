using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.Ai.Domain.Managers.Metering;

namespace PantryCooks.Ai.Domain.Managers.Tasks;

internal sealed class AiTaskConfiguration : IEntityTypeConfiguration<AiTask>
{
    public void Configure(EntityTypeBuilder<AiTask> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("AiTasks");

        // The asking service's id, which is also this one's: chosen by the asker so a redelivery and a retry name one
        // task. Never generated here.
        builder.HasKey(task => task.Id);
        builder.Property(task => task.Id).ValueGeneratedNever();

        builder.Property(task => task.Kind).IsRequired().HasMaxLength(AiLengths.Code);
        builder.Property(task => task.RequestedByService).IsRequired().HasMaxLength(AiLengths.Code);
        builder.Property(task => task.FailureReason).HasMaxLength(AiLengths.ReasonCode);
        builder.Property(task => task.FailureSummary).HasMaxLength(AiLengths.Summary);
        builder.Property(task => task.ModelName).HasMaxLength(AiLengths.ModelName);
        builder.Property(task => task.PromptTemplateId).HasMaxLength(AiLengths.TemplateId);
        builder.Property(task => task.PromptTemplateVersion).HasMaxLength(AiLengths.TemplateVersion);
        builder.Property(task => task.PromptBodyChecksum).HasMaxLength(AiLengths.Checksum);
        builder.Property(task => task.Version).IsConcurrencyToken();

        // What a worker claims: the oldest unclaimed task first.
        builder.HasIndex(task => new { task.Status, task.RequestedAt }).HasDatabaseName("IX_AiTasks_Queue");

        // What a lease sweep reads, and what an account's own read filters on.
        builder.HasIndex(task => task.LeaseExpiresAt).HasDatabaseName("IX_AiTasks_Lease");
        builder.HasIndex(task => new { task.AccountId, task.RequestedAt }).HasDatabaseName("IX_AiTasks_Account");

        // The call records belong to the task: deleting one takes its provenance with it, which is what an account's
        // erasure relies on.
        builder.HasMany(task => task.Calls).WithOne()
            .HasForeignKey(record => record.TaskId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

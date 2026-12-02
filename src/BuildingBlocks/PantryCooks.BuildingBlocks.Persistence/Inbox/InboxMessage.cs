using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace PantryCooks.BuildingBlocks.Persistence.Inbox;

/// <summary>
/// One message a handler has already handled, written in the same transaction as the handler's own changes
/// (<c>.claude/rules/messaging.md</c>, "Consuming"). A second delivery of the same <see cref="MessageId"/> to the
/// same <see cref="Handler"/> finds the row and is completed without running the handler again.
/// </summary>
/// <remarks>
/// Keyed by message <i>and</i> handler: a service may handle one message in two handlers, and each is idempotent
/// on its own. Not owner-scoped: it is transport. Deleted after <see cref="InboxPolicy.Retention"/>, well past
/// any redelivery Service Bus can make.
/// </remarks>
internal sealed class InboxMessage
{
    public Guid MessageId { get; set; }

    /// <summary>The handler's stable name (its type's full name).</summary>
    public string Handler { get; set; } = string.Empty;

    public string EventType { get; set; } = string.Empty;

    /// <summary>The topic and subscription, or the queue, it arrived from.</summary>
    public string Source { get; set; } = string.Empty;

    public DateTimeOffset HandledAt { get; set; }
}

internal sealed class InboxMessageConfiguration : IEntityTypeConfiguration<InboxMessage>
{
    public void Configure(EntityTypeBuilder<InboxMessage> builder)
    {
        builder.ToTable("InboxMessages");

        // The primary key is the idempotency guard: two deliveries racing on two instances cannot both commit.
        builder.HasKey(message => new { message.MessageId, message.Handler });

        builder.Property(message => message.Handler).HasMaxLength(InboxPolicy.HandlerMaxLength);
        builder.Property(message => message.EventType).IsRequired().HasMaxLength(InboxPolicy.EventTypeMaxLength);
        builder.Property(message => message.Source).IsRequired().HasMaxLength(InboxPolicy.SourceMaxLength);

        builder.HasIndex(message => message.HandledAt).HasDatabaseName("IX_InboxMessages_HandledAt");
    }
}

public static class InboxPolicy
{
    public const int HandlerMaxLength = 300;
    public const int EventTypeMaxLength = 200;
    public const int SourceMaxLength = 200;

    /// <summary>How long a handled message is remembered.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(30);
}

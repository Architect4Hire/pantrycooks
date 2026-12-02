using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace PantryCooks.BuildingBlocks.Persistence.Outbox;

public enum OutboxMessageStatus : byte
{
    /// <summary>Waiting to be sent, from <see cref="OutboxMessage.AvailableAt"/>.</summary>
    Pending = 0,

    /// <summary>Claimed by one dispatcher until <see cref="OutboxMessage.LeaseExpiresAt"/>.</summary>
    Leased = 1,

    /// <summary>Accepted by the broker. Deleted after <see cref="OutboxPolicy.SentRetention"/>.</summary>
    Sent = 2,

    /// <summary>
    /// Not accepted after <see cref="OutboxPolicy.MaxAttempts"/> attempts. Nothing sends it again by itself: the
    /// replay path is to set it back to <see cref="Pending"/> (<c>docs/architecture-decisions/rp-0-3-building-blocks.md</c>).
    /// </summary>
    Failed = 3,
}

/// <summary>
/// One message waiting to leave a service: written by <see cref="IOutbox"/> in the same transaction as the state
/// change it describes, and sent by the dispatcher afterwards (<c>.claude/rules/messaging.md</c>, "Publishing").
/// </summary>
/// <remarks>
/// Not owner-scoped: it is transport, read only by the dispatcher. The household or account a message is about is
/// in <see cref="HouseholdId"/> or <see cref="AccountId"/> for the envelope, and a consumer revalidates it.
/// <para>
/// Internal, with its set, so a service cannot write a row except through <see cref="IOutbox"/>, which checks that
/// a service publishes only its own events (<c>.claude/rules/messaging.md</c>, "Publishing").
/// </para>
/// </remarks>
internal sealed class OutboxMessage
{
    /// <summary>The message id on the wire, stable across every retry.</summary>
    public Guid Id { get; set; }

    /// <summary><c>&lt;Service&gt;.&lt;Name&gt;.v&lt;N&gt;</c>.</summary>
    public string EventType { get; set; } = string.Empty;

    /// <summary>The topic or queue it is sent to.</summary>
    public string Destination { get; set; } = string.Empty;

    /// <summary>The JSON contract.</summary>
    public string Body { get; set; } = string.Empty;

    public string CorrelationId { get; set; } = string.Empty;

    public Guid? CausationId { get; set; }

    public Guid? HouseholdId { get; set; }

    public string? AccountId { get; set; }

    /// <summary>The Service Bus session id, for a message that must be handled in order per aggregate.</summary>
    public string? SessionId { get; set; }

    /// <summary>The W3C trace context of the request that wrote it.</summary>
    public string? TraceParent { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    public OutboxMessageStatus Status { get; set; }

    public int Attempts { get; set; }

    /// <summary>Not eligible for sending before this instant: when it was written, or a backoff after a failure.</summary>
    public DateTimeOffset AvailableAt { get; set; }

    /// <summary>The dispatch pass holding it while <see cref="Status"/> is Leased.</summary>
    public Guid? LeasedBy { get; set; }

    public DateTimeOffset? LeaseExpiresAt { get; set; }

    public DateTimeOffset? SentAt { get; set; }

    /// <summary>Why the last attempt failed: the exception's type and the broker's reason, never a body.</summary>
    public string? LastError { get; set; }
}

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("OutboxMessages");
        builder.HasKey(message => message.Id);
        builder.Property(message => message.Id).ValueGeneratedNever();

        builder.Property(message => message.EventType).IsRequired().HasMaxLength(OutboxPolicy.EventTypeMaxLength);
        builder.Property(message => message.Destination).IsRequired().HasMaxLength(OutboxPolicy.DestinationMaxLength);
        builder.Property(message => message.Body).IsRequired();
        builder.Property(message => message.CorrelationId).IsRequired().HasMaxLength(OutboxPolicy.CorrelationIdMaxLength);
        builder.Property(message => message.AccountId).HasMaxLength(OutboxPolicy.AccountIdMaxLength);
        builder.Property(message => message.SessionId).HasMaxLength(OutboxPolicy.SessionIdMaxLength);
        builder.Property(message => message.TraceParent).HasMaxLength(OutboxPolicy.TraceParentMaxLength);
        builder.Property(message => message.LastError).HasMaxLength(OutboxPolicy.LastErrorMaxLength);

        // Status and LeasedBy together guard the claim: as concurrency tokens they are named in the WHERE clause of
        // every UPDATE, so a dispatcher claims only a row still in the state it read, and records an outcome only
        // for a row whose lease it still holds. Two instances of a service never both send one message.
        builder.Property(message => message.Status).IsConcurrencyToken();
        builder.Property(message => message.LeasedBy).IsConcurrencyToken();

        // The dispatcher's two claim queries: due Pending rows, and Leased rows whose lease ran out.
        builder.HasIndex(message => new { message.Status, message.AvailableAt })
            .HasDatabaseName("IX_OutboxMessages_Status_AvailableAt");
        builder.HasIndex(message => new { message.Status, message.LeaseExpiresAt })
            .HasDatabaseName("IX_OutboxMessages_Status_LeaseExpiresAt");
    }
}

/// <summary>Limits and timing of the transactional outbox, shared by its table and its dispatcher.</summary>
public static class OutboxPolicy
{
    public const int EventTypeMaxLength = 200;
    public const int DestinationMaxLength = 100;
    public const int CorrelationIdMaxLength = 64;
    public const int AccountIdMaxLength = 128;
    public const int SessionIdMaxLength = 128;
    public const int TraceParentMaxLength = 128;
    public const int LastErrorMaxLength = 1000;

    /// <summary>How many due messages one dispatch pass claims.</summary>
    public const int BatchSize = 50;

    /// <summary>Attempts before a message is marked Failed rather than tried again.</summary>
    public const int MaxAttempts = 10;

    /// <summary>How long a claim holds before another dispatch pass may take the message over.</summary>
    public static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(2);

    /// <summary>How long a sent message is kept, for diagnosis, before it is deleted.</summary>
    public static readonly TimeSpan SentRetention = TimeSpan.FromDays(7);

    private static readonly TimeSpan MaxBackoff = TimeSpan.FromMinutes(5);

    /// <summary>Doubling backoff after a failed send: 5s, 10s, 20s, … capped at five minutes.</summary>
    public static TimeSpan BackoffFor(int attempts)
    {
        var exponent = Math.Clamp(attempts - 1, 0, 16);
        var seconds = Math.Min(5 * Math.Pow(2, exponent), MaxBackoff.TotalSeconds);
        return TimeSpan.FromSeconds(seconds);
    }
}

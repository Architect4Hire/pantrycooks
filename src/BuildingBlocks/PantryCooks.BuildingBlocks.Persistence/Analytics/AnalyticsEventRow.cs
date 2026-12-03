using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.BuildingBlocks.Analytics;

namespace PantryCooks.BuildingBlocks.Persistence.Analytics;

/// <summary>
/// One recorded funnel event in the recording service's own schema (RP.0.11, NF-11): what happened, when, in which
/// service, and the declared fields of the catalogue's event as JSON.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="AccountId"/> is the whole of the identity a row can hold, and it is set only when the account
/// consented to <c>analytics</c> (RP.0.8, PC-47); otherwise the row is an anonymous count. There is no visitor
/// id, no household id, no network address and no user agent — a question no field can answer is not asked.
/// </para>
/// <para>
/// Platform-owned, like the outbox and inbox: the table is mapped into every service's schema by
/// <see cref="ServiceDbContext"/>, and only <c>AnalyticsRecorder</c> writes a row, so a service cannot record
/// something the catalogue does not declare.
/// </para>
/// </remarks>
internal sealed class AnalyticsEventRow
{
    /// <summary>A version-7 GUID made from <see cref="OccurredAt"/>, so rows sort by time.</summary>
    public Guid Id { get; set; }

    /// <summary>The catalogue's event name, e.g. <c>recipe_viewed</c>.</summary>
    public string EventName { get; set; } = string.Empty;

    /// <summary>The version of that event's field list.</summary>
    public int Version { get; set; }

    /// <summary>The service that recorded it.</summary>
    public string Service { get; set; } = string.Empty;

    /// <summary>
    /// The account the event belongs to, with its consent; null for an anonymous count. Dropped from a row older
    /// than <c>AnalyticsOptions.SubjectRetention</c>, which leaves the count and takes away the person.
    /// </summary>
    public Guid? AccountId { get; set; }

    /// <summary>
    /// The span of the request that recorded it: the server's own identifier for that one request, so rows of one
    /// request can be read together and found in the trace.
    /// </summary>
    /// <remarks>
    /// Deliberately **not** the correlation id. The gateway accepts an <c>X-Correlation-Id</c> from the caller, and
    /// a trace id can come from the caller's <c>traceparent</c>; either would let a visitor write characters of
    /// their own into a row, and send the same value on every request to make themselves an identifier the
    /// catalogue's rules forbid (RP.0.11, PC-83). A span id is made here, at random, per request.
    /// </remarks>
    public string SpanId { get; set; } = string.Empty;

    public DateTimeOffset OccurredAt { get; set; }

    /// <summary>The event's declared fields: ids, counts, durations, flags, choices and tokens. Never text.</summary>
    public string Fields { get; set; } = "{}";
}

internal sealed class AnalyticsEventRowConfiguration : IEntityTypeConfiguration<AnalyticsEventRow>
{
    public void Configure(EntityTypeBuilder<AnalyticsEventRow> builder)
    {
        builder.ToTable("AnalyticsEvents");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Id).ValueGeneratedNever();

        builder.Property(row => row.EventName).IsRequired().HasMaxLength(AnalyticsPolicy.EventNameMaxLength);
        builder.Property(row => row.Service).IsRequired().HasMaxLength(AnalyticsPolicy.ServiceNameMaxLength);
        builder.Property(row => row.SpanId).IsRequired().HasMaxLength(AnalyticsPolicy.SpanIdMaxLength);
        builder.Property(row => row.Fields).IsRequired().HasMaxLength(AnalyticsPolicy.FieldsMaxLength);

        // The two reads the store is for: an event over a period, and one account's own rows (its export and its
        // erasure). Both inside the recording service's schema; nothing joins across one.
        builder.HasIndex(row => new { row.EventName, row.OccurredAt })
            .HasDatabaseName("IX_AnalyticsEvents_EventName_OccurredAt");
        builder.HasIndex(row => row.AccountId).HasDatabaseName("IX_AnalyticsEvents_AccountId");
        builder.HasIndex(row => row.OccurredAt).HasDatabaseName("IX_AnalyticsEvents_OccurredAt");
    }
}

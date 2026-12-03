using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Threading.Channels;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Analytics;
using PantryCooks.BuildingBlocks.Time;

namespace PantryCooks.BuildingBlocks.Persistence.Analytics;

/// <summary>What one event looks like between the recorder and the writer.</summary>
internal sealed record PendingAnalyticsEvent(
    Guid Id, string EventName, int Version, string Service, Guid? AccountId, string SpanId,
    DateTimeOffset OccurredAt, string Fields);

/// <summary>Counters for the funnel itself: what was recorded, what was written, and what a full buffer dropped.</summary>
internal static class AnalyticsTelemetry
{
    public const string Name = "PantryCooks.Analytics";

    private static readonly Meter Meter = new(Name);

    public static readonly Counter<long> Recorded = Meter.CreateCounter<long>(
        "pantrycooks.analytics.recorded", "{event}", "Events accepted into the buffer.");

    public static readonly Counter<long> Dropped = Meter.CreateCounter<long>(
        "pantrycooks.analytics.dropped", "{event}", "Events a full buffer or a failed write dropped.");

    public static readonly Counter<long> Written = Meter.CreateCounter<long>(
        "pantrycooks.analytics.written", "{event}", "Events written to the service's store.");

    public static readonly Counter<long> SubjectsDropped = Meter.CreateCounter<long>(
        "pantrycooks.analytics.subjects_dropped", "{row}", "Rows whose account was dropped at its retention.");
}

/// <summary>
/// The bounded queue between a request and the writer (RP.0.11). It is deliberately lossy: when it is full the
/// event is dropped and counted, because a request must never wait on measurement.
/// </summary>
internal sealed class AnalyticsBuffer
{
    private readonly Channel<PendingAnalyticsEvent> channel;
    private long dropped;

    public AnalyticsBuffer(IOptions<AnalyticsOptions> options) =>
        channel = Channel.CreateBounded<PendingAnalyticsEvent>(
            new BoundedChannelOptions(options.Value.BufferCapacity)
            {
                // Wait, with TryWrite only: a writer that would wait is told no instead, so the drop is counted
                // rather than silent (the Drop* modes return true and say nothing) and the request never blocks.
                FullMode = BoundedChannelFullMode.Wait,
                SingleReader = true,
            });

    public ChannelReader<PendingAnalyticsEvent> Reader => channel.Reader;

    /// <summary>How many events were dropped rather than written, since this host started.</summary>
    public long Dropped => Interlocked.Read(ref dropped);

    public void Write(PendingAnalyticsEvent recorded)
    {
        // False when the buffer is full, or once it is completed at shutdown.
        if (channel.Writer.TryWrite(recorded))
        {
            AnalyticsTelemetry.Recorded.Add(1, new KeyValuePair<string, object?>("event", recorded.EventName));
            return;
        }

        Drop(1, recorded.EventName);
    }

    public void Drop(long count, string eventName)
    {
        Interlocked.Add(ref dropped, count);
        AnalyticsTelemetry.Dropped.Add(count, new KeyValuePair<string, object?>("event", eventName));
    }

    public void Complete() => channel.Writer.TryComplete();
}

/// <summary>
/// Records a catalogued event for this request (RP.0.11): it checks the event and its fields against
/// <see cref="AnalyticsCatalogue"/>, names the account only when <see cref="IAnalyticsSubject"/> says it may, and
/// hands the row to the buffer. It reads nothing from the request but the caller's validated token. It writes
/// nothing itself, opens no transaction and never touches the request's
/// <c>DbContext</c>, so a recorded event cannot roll back a save or slow one down.
/// </summary>
internal sealed class AnalyticsRecorder(
    AnalyticsBuffer buffer,
    IAnalyticsSubject subject,
    IClock clock,
    IOptions<ServicePersistenceOptions> service,
    IOptions<AnalyticsOptions> options) : IAnalyticsLog
{
    public void Record(string eventName, Action<AnalyticsFieldSet>? fields = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventName);

        var definition = AnalyticsCatalogue.Find(eventName)
            ?? throw new AnalyticsContractException(
                $"The analytics catalogue declares no event \"{eventName}\". Add it to AnalyticsCatalogue, with its fields, in the same change.");

        // Validated whether or not recording is switched off, so a call site cannot pass review in a host that
        // records nothing and then fail in one that does.
        var set = new AnalyticsFieldSet(definition);
        fields?.Invoke(set);
        var json = set.ToJson();

        if (!options.Value.Enabled)
        {
            return;
        }

        var occurredAt = clock.UtcNow;
        buffer.Write(new PendingAnalyticsEvent(
            Guid.CreateVersion7(occurredAt),
            definition.Name,
            definition.Version,
            Truncate(service.Value.ServiceName, AnalyticsPolicy.ServiceNameMaxLength),
            subject.AccountId,
            SpanId(),
            occurredAt,
            json));
    }

    /// <summary>
    /// The server's own identifier for this request: the current span, or a fresh random one where there is no
    /// activity (a job, a test). Never the correlation id and never the trace id, both of which a caller can
    /// choose: a visitor who sent the same value on every request would be writing their own identifier — and
    /// their own characters — into rows that must hold neither (PC-83).
    /// </summary>
    private static string SpanId() =>
        Activity.Current?.SpanId.ToHexString() ?? ActivitySpanId.CreateRandom().ToHexString();

    /// <summary>The service's own name, held to the column. A name longer than this is a misconfiguration.</summary>
    private static string Truncate(string value, int length) => value.Length <= length ? value : value[..length];
}

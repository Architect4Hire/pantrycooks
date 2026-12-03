using PantryCooks.BuildingBlocks.Analytics;

namespace PantryCooks.BuildingBlocks.Testing;

/// <summary>One event a test captured: its name and the fields it carried, as JSON.</summary>
public sealed record CapturedAnalyticsEvent(string EventName, int Version, string Fields);

/// <summary>
/// An <see cref="IAnalyticsLog"/> for a service's own tests: it checks the event and its fields against the real
/// catalogue — so a call site that would be refused in a running service is refused here — and keeps what was
/// recorded instead of writing it. The subject is not its business: a test of consent uses the service's host, where
/// the real recorder reads the caller's token.
/// </summary>
public sealed class AnalyticsCapture : IAnalyticsLog
{
    private readonly List<CapturedAnalyticsEvent> recorded = [];

    public IReadOnlyList<CapturedAnalyticsEvent> Recorded
    {
        get
        {
            lock (recorded)
            {
                return [.. recorded];
            }
        }
    }

    /// <summary>The one event recorded, failing when none or several were.</summary>
    public CapturedAnalyticsEvent Single(string eventName) =>
        Recorded.Single(captured => captured.EventName == eventName);

    public void Record(string eventName, Action<AnalyticsFieldSet>? fields = null)
    {
        var definition = AnalyticsCatalogue.Find(eventName)
            ?? throw new AnalyticsContractException($"The analytics catalogue declares no event \"{eventName}\".");

        var set = new AnalyticsFieldSet(definition);
        fields?.Invoke(set);
        var json = set.ToJson();

        lock (recorded)
        {
            recorded.Add(new CapturedAnalyticsEvent(definition.Name, definition.Version, json));
        }
    }
}

namespace PantryCooks.BuildingBlocks.Analytics;

/// <summary>
/// Records a first-party funnel event (RP.0.11, NF-11). Called from a Facade, which knows what the request did;
/// never from a controller, a repository or the browser, and never from a model's tool call.
/// </summary>
/// <remarks>
/// <para>
/// Recording never slows or fails what the person asked for: the row goes into a bounded buffer and a background
/// writer saves it in batches. A full buffer drops rows and counts the drops, so measurement is approximate by
/// design — it is never a reason to refuse a request.
/// </para>
/// <para>
/// **The subject is not the caller's to give.** The account an event belongs to is read from the gateway-signed
/// token and kept only with that account's <c>analytics</c> consent; without consent, and for every visitor who is
/// not signed in, the row is an anonymous count. No overload takes an account, a household or a visitor id.
/// </para>
/// </remarks>
public interface IAnalyticsLog
{
    /// <summary>
    /// Records <paramref name="eventName"/> — a constant of <see cref="AnalyticsEventNames"/> — with the fields
    /// <paramref name="fields"/> sets.
    /// </summary>
    /// <exception cref="AnalyticsContractException">
    /// The catalogue does not declare the event, a field it was given, that field's kind or value, or a required
    /// field was not set.
    /// </exception>
    void Record(string eventName, Action<AnalyticsFieldSet>? fields = null);
}

/// <summary>
/// Whether the request this scope serves may be recorded with an identifier, and which account's it is
/// (RP.0.11; the consent itself is RP.0.8's, PC-47).
/// </summary>
public interface IAnalyticsSubject
{
    /// <summary>
    /// The account every event recorded in this scope belongs to, or null — an anonymous count — when nobody is
    /// signed in, when the account has not consented to <c>analytics</c>, or when a service is acting as itself.
    /// </summary>
    Guid? AccountId { get; }
}

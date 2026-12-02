using System.Diagnostics;

namespace PantryCooks.Gateway.Edge;

/// <summary>
/// The correlation identifier the edge stamps on every request (<c>.claude/rules/gateway.md</c>, "Edge policy").
/// </summary>
/// <remarks>
/// Distributed tracing across services is W3C <c>traceparent</c>'s job and OpenTelemetry already carries it
/// (<c>.claude/rules/aspire.md</c>). This is the identifier a person can read back to a trace: it is echoed to
/// the caller, tagged on the current activity, and forwarded to the host that answers. A caller-supplied value
/// is accepted only when it is a plain identifier, so a header cannot smuggle anything into a log line.
/// </remarks>
public static class CorrelationId
{
    public const string HeaderName = "X-Correlation-Id";

    private const int MaxLength = 64;

    public static WebApplication UseCorrelationId(this WebApplication app)
    {
        app.Use((context, next) =>
        {
            var supplied = context.Request.Headers[HeaderName].ToString();
            var correlationId = IsAcceptable(supplied) ? supplied : Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N");

            context.Request.Headers[HeaderName] = correlationId;
            context.Response.Headers[HeaderName] = correlationId;
            Activity.Current?.SetTag("pantrycooks.correlation_id", correlationId);

            return next(context);
        });

        return app;
    }

    private static bool IsAcceptable(string value) =>
        value.Length is > 0 and <= MaxLength
        && value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');
}

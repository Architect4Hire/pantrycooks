using System.Diagnostics;
using Microsoft.AspNetCore.Http;

namespace PantryCooks.BuildingBlocks.Messages;

/// <summary>The message being handled right now, when there is one: what a message it causes is correlated with.</summary>
/// <param name="MessageId">The inbound message's id — the causation id of everything its handler publishes.</param>
/// <param name="CorrelationId">The inbound message's correlation id, carried forward unchanged.</param>
public sealed record InboundMessageScope(Guid MessageId, string CorrelationId);

/// <summary>
/// Where an outbound message's <c>CorrelationId</c> and <c>CausationId</c> come from
/// (<c>.claude/rules/messaging.md</c>, "Envelope"): the message being handled if there is one, otherwise the
/// request's <c>X-Correlation-Id</c> the gateway stamped, otherwise the current trace.
/// </summary>
public interface IMessageCorrelation
{
    string CorrelationId { get; }

    Guid? CausationId { get; }
}

public sealed class MessageCorrelation(IHttpContextAccessor accessor) : IMessageCorrelation
{
    /// <summary>The header the gateway stamps on every request it forwards.</summary>
    public const string CorrelationHeader = "X-Correlation-Id";

    private const int MaxLength = 64;

    private static readonly AsyncLocal<InboundMessageScope?> Current = new();

    /// <summary>Sets the message being handled for the rest of this asynchronous flow; disposing restores the last.</summary>
    public static IDisposable Begin(InboundMessageScope scope)
    {
        var previous = Current.Value;
        Current.Value = scope;
        return new Restore(previous);
    }

    public static InboundMessageScope? Inbound => Current.Value;

    public string CorrelationId =>
        Current.Value?.CorrelationId
        ?? FromRequest()
        ?? Activity.Current?.TraceId.ToString()
        ?? Guid.NewGuid().ToString("N");

    public Guid? CausationId => Current.Value?.MessageId;

    private string? FromRequest()
    {
        var value = accessor.HttpContext?.Request.Headers[CorrelationHeader].ToString();

        // The gateway accepts only a plain identifier; anything else here did not come through it.
        return value is { Length: > 0 and <= MaxLength }
            && value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_')
                ? value
                : null;
    }

    private sealed class Restore(InboundMessageScope? previous) : IDisposable
    {
        public void Dispose() => Current.Value = previous;
    }
}

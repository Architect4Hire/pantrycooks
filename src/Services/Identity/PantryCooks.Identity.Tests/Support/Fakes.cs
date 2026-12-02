using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.Identity.Domain.Gateways;

namespace PantryCooks.Identity.Tests.Support;

/// <summary>Account email, kept instead of sent: what a test reads a confirmation or reset link from.</summary>
public sealed class RecordingAccountMessages : IAccountMessageGateway
{
    private readonly ConcurrentQueue<AccountMessage> sent = new();

    /// <summary>Set to make every send fail, as a mail server that is down would.</summary>
    public bool Refuse { get; set; }

    public IReadOnlyList<AccountMessage> Sent => [.. sent];

    public Task<bool> SendAsync(AccountMessage message, CancellationToken cancellationToken)
    {
        if (Refuse)
        {
            return Task.FromResult(false);
        }

        sent.Enqueue(message);
        return Task.FromResult(true);
    }

    /// <summary>The last message of a kind sent to an address, and the token it carried.</summary>
    public AccountMessage Last(AccountMessageKind kind, string email) =>
        sent.Last(message => message.Kind == kind && string.Equals(message.Email, email, StringComparison.OrdinalIgnoreCase));

    public int Count(AccountMessageKind kind, string email) =>
        sent.Count(message => message.Kind == kind && string.Equals(message.Email, email, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Who the request is from, set by the test: a user, a service, or nobody.</summary>
public sealed class TestCaller : ICurrentCaller
{
    public string? AccountId { get; private set; }

    public string? ServiceName { get; private set; }

    public bool IsUser { get; private set; }

    public bool IsService { get; private set; }

    public void SignedIn(Guid accountId)
    {
        (IsUser, IsService, AccountId, ServiceName) = (true, false, accountId.ToString(), null);
    }

    public void Service(string name, Guid? onBehalfOf = null)
    {
        (IsUser, IsService, AccountId, ServiceName) = (false, true, onBehalfOf?.ToString(), name);
    }

    public void Anonymous()
    {
        (IsUser, IsService, AccountId, ServiceName) = (false, false, null, null);
    }
}

/// <summary>
/// Every line the service logged, as text: the message with its values filled in, each value on its own, each
/// scope, and the exception. What the test for "a sensitive field never reaches a log" (NF-09) searches.
/// </summary>
public sealed class RecordingLogs : ILoggerProvider
{
    private readonly ConcurrentQueue<string> lines = new();

    public IReadOnlyList<string> Lines => [.. lines];

    /// <summary>Everything logged, as one string to search.</summary>
    public string Text => string.Join("\n", lines);

    public void Clear() => lines.Clear();

    public ILogger CreateLogger(string categoryName) => new QueueLogger(categoryName, lines);

    public void Dispose() => GC.SuppressFinalize(this);

    private sealed class QueueLogger(string category, ConcurrentQueue<string> lines) : ILogger
    {
        public IDisposable BeginScope<TState>(TState state)
            where TState : notnull
        {
            lines.Enqueue($"{category} scope: {state}");
            return NullScope.Instance;
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);

            // The formatted message, then the state itself — a structured log's values are what a sink writes,
            // so a value that never appears in the message can still reach a log through them.
            lines.Enqueue($"{category} {logLevel}: {formatter(state, exception)}");
            lines.Enqueue($"{category} state: {state}");

            if (state is IReadOnlyList<KeyValuePair<string, object?>> values)
            {
                foreach (var (key, value) in values)
                {
                    lines.Enqueue($"{category} {key}={value}");
                }
            }

            if (exception is not null)
            {
                lines.Enqueue($"{category} exception: {exception}");
            }
        }

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();

            public void Dispose()
            {
            }
        }
    }
}

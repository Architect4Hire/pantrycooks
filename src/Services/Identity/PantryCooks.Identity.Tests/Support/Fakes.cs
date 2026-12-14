using System.Collections.Concurrent;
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

    /// <summary>What the gateway's token said about the <c>analytics</c> purpose (RP.0.11).</summary>
    public bool HasAnalyticsConsent { get; private set; }

    /// <summary>The platform roles the token carries (RP.3.1); none unless a test sets them.</summary>
    public IReadOnlyList<string> PlatformRoles { get; set; } = [];

    public void SignedIn(Guid accountId, bool analyticsConsent = false)
    {
        (IsUser, IsService, AccountId, ServiceName, HasAnalyticsConsent) =
            (true, false, accountId.ToString(), null, analyticsConsent);
    }

    public void Service(string name, Guid? onBehalfOf = null)
    {
        (IsUser, IsService, AccountId, ServiceName, HasAnalyticsConsent) = (false, true, onBehalfOf?.ToString(), name, false);
    }

    public void Anonymous()
    {
        (IsUser, IsService, AccountId, ServiceName, HasAnalyticsConsent) = (false, false, null, null, false);
    }
}

/// <summary>
/// Every log entry the host writes, at every level and from every category, as text: its rendered message, each
/// structured value and any exception. What a test reads to prove a value never reached a log (NF-09).
/// </summary>
public sealed class RecordingLogs : Microsoft.Extensions.Logging.ILoggerProvider
{
    private readonly ConcurrentQueue<string> entries = new();

    public IReadOnlyList<string> Entries => [.. entries];

    public Microsoft.Extensions.Logging.ILogger CreateLogger(string categoryName) => new Logger(categoryName, entries);

    public void Dispose()
    {
    }

    private sealed class Logger(string category, ConcurrentQueue<string> entries) : Microsoft.Extensions.Logging.ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            entries.Enqueue($"{category} scope: {Describe(state)}");
            return null;
        }

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(
            Microsoft.Extensions.Logging.LogLevel logLevel,
            Microsoft.Extensions.Logging.EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            entries.Enqueue($"{logLevel} {category}: {formatter(state, exception)} | {Describe(state)} | {exception}");

        private static string Describe(object? state) =>
            state is IEnumerable<KeyValuePair<string, object?>> values
                ? string.Join("; ", values.Select(value => $"{value.Key}={Render(value.Value)}"))
                : state?.ToString() ?? string.Empty;

        private static string Render(object? value) =>
            value is System.Collections.IEnumerable items and not string
                ? string.Join(",", items.Cast<object?>())
                : value?.ToString() ?? string.Empty;
    }
}

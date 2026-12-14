using System.Collections.Concurrent;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.Media.Contracts;
using PantryCooks.Media.Domain.Gateways.Scanning;
using PantryCooks.Media.Domain.Gateways.Storage;
using PantryCooks.Media.Domain.Managers.Storage;

namespace PantryCooks.Media.Tests.Support;

/// <summary>
/// Object storage in memory, holding its keys exactly as the real one does: it refuses a container or a key
/// <see cref="ObjectKeyGrammar"/> did not produce, so a test that proves the grammar is enforced proves it against
/// the same checks.
/// </summary>
public sealed class FakeObjectStore : IPrivateObjectStore
{
    private readonly ConcurrentDictionary<string, byte[]> objects = new(StringComparer.Ordinal);

    /// <summary>Makes every write fail as storage being unavailable, as a provider outage would.</summary>
    public bool Unavailable { get; set; }

    /// <summary>
    /// Keeps the bytes and then fails: a write that reached the service and lost its answer, which is what leaves an
    /// object nothing names.
    /// </summary>
    public bool FailAfterWriting { get; set; }

    /// <summary>
    /// Runs when a prefix is deleted, with true on the first call only, so a test can commit something during an
    /// erasure's first sweep — the window the second sweep exists for.
    /// </summary>
    public Action<bool>? OnDeletePrefix { get; set; }

    private int prefixDeletes;

    /// <summary>Every key the store holds, container and key.</summary>
    public IReadOnlyCollection<string> Keys => [.. objects.Keys];

    /// <summary>How many times bytes were read, so a test can prove a conditional request read none.</summary>
    public int Reads { get; private set; }

    public int CountIn(string container) =>
        objects.Keys.Count(key => key.StartsWith(container + "/", StringComparison.Ordinal));

    public byte[]? Read(string container, string key) =>
        objects.TryGetValue($"{container}/{key}", out var bytes) ? bytes : null;

    /// <summary>Removes an object behind the service's back, as a storage lifecycle rule or an operator would.</summary>
    public void Forget(string container, string key) => objects.TryRemove($"{container}/{key}", out _);

    public Task PutAsync(
        string container, string key, string mediaType, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        Check(container, key);

        if (Unavailable)
        {
            throw new ObjectStoreUnavailableException("The test store is unavailable.", new IOException());
        }

        objects[$"{container}/{key}"] = bytes.ToArray();

        if (FailAfterWriting)
        {
            throw new ObjectStoreUnavailableException("The test store lost its answer.", new IOException());
        }

        return Task.CompletedTask;
    }

    public Task<byte[]?> GetAsync(string container, string key, CancellationToken cancellationToken)
    {
        Check(container, key);
        Reads++;

        if (Unavailable)
        {
            throw new ObjectStoreUnavailableException("The test store is unavailable.", new IOException());
        }

        return Task.FromResult(Read(container, key));
    }

    public Task<int> DeletePrefixAsync(string container, string keyPrefix, CancellationToken cancellationToken)
    {
        if (!ObjectKeyGrammar.IsOwnContainer(container) || !ObjectKeyGrammar.IsWellFormedAssetPrefix(keyPrefix))
        {
            throw new InvalidOperationException($"'{container}/{keyPrefix}' is not a prefix ObjectKeyGrammar produces.");
        }

        OnDeletePrefix?.Invoke(Interlocked.Increment(ref prefixDeletes) == 1);

        var removed = 0;
        foreach (var key in objects.Keys.Where(key => key.StartsWith($"{container}/{keyPrefix}", StringComparison.Ordinal)))
        {
            if (objects.TryRemove(key, out _))
            {
                removed++;
            }
        }

        return Task.FromResult(removed);
    }

    private static void Check(string container, string key)
    {
        if (!ObjectKeyGrammar.IsOwnContainer(container) || !ObjectKeyGrammar.IsWellFormed(key))
        {
            throw new InvalidOperationException($"'{container}/{key}' is not a key ObjectKeyGrammar produces.");
        }
    }
}

/// <summary>A scanner a test sets the verdict of.</summary>
public sealed class FakeScanner : IMalwareScanGateway
{
    public MalwareScanVerdict Verdict { get; set; } = MalwareScanVerdict.Clean;

    public string Engine { get; set; } = "ClamAV 1.5.5/27800";

    /// <summary>How many files it was asked about, so a test can prove the scan happened before the write.</summary>
    public int Scans { get; private set; }

    /// <summary>The bytes it was last given.</summary>
    public byte[] LastScanned { get; private set; } = [];

    /// <summary>Runs while the scanner has the file, for a test about what can happen during a slow scan.</summary>
    public Action? OnScan { get; set; }

    public Task<MalwareScanResult> ScanAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        Scans++;
        LastScanned = bytes.ToArray();
        OnScan?.Invoke();

        return Task.FromResult(Verdict == MalwareScanVerdict.Unavailable
            ? MalwareScanResult.Unavailable
            : new MalwareScanResult(Verdict, Engine));
    }
}

/// <summary>Who the request is from: a signed-in account, or nobody.</summary>
public sealed class FakeCaller : ICurrentCaller
{
    public string? AccountId { get; set; }

    public string? ServiceName { get; set; }

    public bool IsUser => AccountId is not null && ServiceName is null;

    public bool IsService => ServiceName is not null;

    public bool HasAnalyticsConsent { get; set; }

    /// <summary>The platform roles the token carries (RP.3.1); Media records no admin action.</summary>
    public IReadOnlyList<string> PlatformRoles { get; set; } = [];
}

/// <summary>The containers a test needs none of: its store is a dictionary.</summary>
internal sealed class NoContainers : IObjectContainerInitializer
{
    public Task EnsurePrivateContainersAsync(IEnumerable<string> containers, CancellationToken cancellationToken) =>
        Task.CompletedTask;
}

/// <summary>
/// Stands in for the Worker's own handler so the host has a route for <see cref="ProcessAssetV1"/> and a test can
/// deliver one. The rendering itself is driven through the facade, as the worker drives it.
/// </summary>
internal sealed class RecordingProcessAssetHandler : IIntegrationMessageHandler<ProcessAssetV1>
{
    public static readonly List<ProcessAssetV1> Received = [];

    public Task HandleAsync(ProcessAssetV1 message, MessageContext context, CancellationToken cancellationToken)
    {
        lock (Received)
        {
            Received.Add(message);
        }

        return Task.CompletedTask;
    }
}

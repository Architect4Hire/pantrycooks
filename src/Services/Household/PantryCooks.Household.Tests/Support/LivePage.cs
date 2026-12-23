using System.Diagnostics;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using PantryCooks.Household.Api.Realtime;

namespace PantryCooks.Household.Tests.Support;

/// <summary>What a notice says (RP.5.7), as a page's own decoder reads it: no content, and never an account id.</summary>
public sealed record LiveNotice(string Change, Guid? ListId, string? By);

/// <summary>
/// One member's open page on a household's hub (SL-06, NF-05, RP.5.7), over the test server's own sockets: the same
/// handshake a browser makes, with the gateway's user token on it and the household in the path.
/// </summary>
public sealed class LivePage : IAsyncDisposable
{
    private readonly HubConnection connection;
    private readonly Channel<(LiveNotice Notice, long Ticks)> notices =
        Channel.CreateUnbounded<(LiveNotice, long)>();

    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private LivePage(HubConnection connection)
    {
        this.connection = connection;
        connection.On<LiveNotice>(HouseholdHub.ChangedMethod, notice => notices.Writer.TryWrite((notice, Stopwatch.GetTimestamp())));
        connection.Closed += _ =>
        {
            closed.TrySetResult();
            return Task.CompletedTask;
        };
    }

    /// <summary>Opens the page's connection, as the browser does: no negotiation, one WebSocket, the token on it.</summary>
    public static async Task<LivePage> OpenAsync(
        HouseholdApiFactory api, string householdSlug, Guid accountId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(api);

        var token = api.UserToken(accountId);
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(api.Server.BaseAddress, $"hubs/household/{householdSlug}"), options =>
            {
                options.SkipNegotiation = true;
                options.Transports = HttpTransportType.WebSockets;
                options.WebSocketFactory = async (context, ct) =>
                {
                    var client = api.Server.CreateWebSocketClient();
                    client.ConfigureRequest = request => request.Headers["Authorization"] = $"Bearer {token}";
                    return await client.ConnectAsync(context.Uri, ct).ConfigureAwait(false);
                };
            })
            .Build();

        var page = new LivePage(connection);
        await connection.StartAsync(cancellationToken).ConfigureAwait(false);
        return page;
    }

    /// <summary>
    /// Whether the connection is refused, as it is for anybody who is not in the household: the hub lets no page join a
    /// household it has not entered, so the connection closes instead of joining. It is not told why, and neither is
    /// this: a refusal must not say whether the household exists.
    /// </summary>
    public static async Task<bool> RefusedAsync(
        HouseholdApiFactory api, string householdSlug, Guid accountId, CancellationToken cancellationToken)
    {
        LivePage? page = null;
        try
        {
            page = await OpenAsync(api, householdSlug, accountId, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception)
        {
            return true;
        }

        await using (page.ConfigureAwait(false))
        {
            return await page.ClosedAsync(TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Whether the server closed the connection within <paramref name="within"/>.</summary>
    public async Task<bool> ClosedAsync(TimeSpan within, CancellationToken cancellationToken)
    {
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        waiting.CancelAfter(within);
        try
        {
            await closed.Task.WaitAsync(waiting.Token).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>The next notice, and how long it took to arrive from <paramref name="sentAt"/>.</summary>
    public async Task<(LiveNotice Notice, TimeSpan Took)> NextAsync(long sentAt, TimeSpan within, CancellationToken cancellationToken)
    {
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        waiting.CancelAfter(within);
        var (notice, ticks) = await notices.Reader.ReadAsync(waiting.Token).ConfigureAwait(false);
        return (notice, Stopwatch.GetElapsedTime(sentAt, ticks));
    }

    /// <summary>Whether nothing at all arrives in <paramref name="within"/>: what another household's page must see.</summary>
    public async Task<bool> SilentAsync(TimeSpan within, CancellationToken cancellationToken)
    {
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        waiting.CancelAfter(within);
        try
        {
            await notices.Reader.ReadAsync(waiting.Token).ConfigureAwait(false);
            return false;
        }
        catch (OperationCanceledException)
        {
            return true;
        }
    }

    public async ValueTask DisposeAsync() => await connection.DisposeAsync().ConfigureAwait(false);
}

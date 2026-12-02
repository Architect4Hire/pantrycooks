using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace PantryCooks.Identity.Domain.Gateways;

/// <summary>
/// What actually delivers an account email: SMTP today (PC-33), a Notifications command later. Called only by
/// <see cref="AccountMessageSender"/>, never on a request.
/// </summary>
public interface IAccountMessageTransport
{
    /// <summary>True when the message was handed to the mail server; false when it could not be, never a throw.</summary>
    Task<bool> SendAsync(AccountMessage message, CancellationToken cancellationToken);
}

/// <summary>
/// Account email, taken off the request (RP.0.5 review): a request that sends a link and one that does not —
/// a new address and a known one, a confirmed address and an unknown one — take the same time, so how long an answer
/// takes says nothing about whether an account exists. The queue is in memory and bounded: a message is lost if the
/// process stops before it is sent, which the person recovers from by asking for the link again (PC-33).
/// </summary>
internal sealed class AccountMessageQueue(ILogger<AccountMessageQueue> logger) : IAccountMessageGateway
{
    public const int Capacity = 1_000;

    private readonly Channel<AccountMessage> channel = Channel.CreateBounded<AccountMessage>(
        new BoundedChannelOptions(Capacity) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

    public ChannelReader<AccountMessage> Reader => channel.Reader;

    public Task<bool> SendAsync(AccountMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (channel.Writer.TryWrite(message))
        {
            return Task.FromResult(true);
        }

        logger.LogWarning("The account email queue is full; {Kind} email for account {AccountId} not sent.", message.Kind, message.AccountId);
        return Task.FromResult(false);
    }
}

/// <summary>Drains <see cref="AccountMessageQueue"/> to the transport, one message at a time.</summary>
internal sealed class AccountMessageSender(AccountMessageQueue queue, IAccountMessageTransport transport) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var message in queue.Reader.ReadAllAsync(stoppingToken).ConfigureAwait(false))
        {
            // The transport logs its own failure by type and never throws.
            await transport.SendAsync(message, stoppingToken).ConfigureAwait(false);
        }
    }
}

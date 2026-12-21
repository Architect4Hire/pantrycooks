using MailKit.Security;
using PantryCooks.BuildingBlocks.Mail;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using PantryCooks.Identity.Domain;
using PantryCooks.Identity.Domain.Gateways;
using PantryCooks.Identity.Domain.Gateways.Smtp;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Tests.Support;

namespace PantryCooks.Identity.Tests.Accounts;

/// <summary>
/// What the RP.0.5 review asked for: one inbox cannot be flooded with links, a session left open cannot be used to
/// guess the password, a name cannot hide a right-to-left override, and no request waits on the mail server.
/// </summary>
public sealed class AbuseTests : IAsyncLifetime
{
    private IdentityHost identity = null!;

    public async ValueTask InitializeAsync() => identity = await IdentityHost.CreateAsync();

    public ValueTask DisposeAsync() => identity.DisposeAsync();

    private Task RequestResetAsync(string email) =>
        identity.Accounts(accounts => accounts.RequestPasswordResetAsync(new AccountEmailViewModel(email), CancellationToken.None));

    private Task ResendAsync(string email) =>
        identity.Accounts(accounts => accounts.ResendConfirmationAsync(new AccountEmailViewModel(email), CancellationToken.None));

    [Fact]
    public async Task One_account_is_sent_at_most_one_reset_link_a_minute_however_often_it_is_asked()
    {
        await identity.ConfirmedAccountAsync("sam@example.com");

        await RequestResetAsync("sam@example.com");
        await RequestResetAsync("sam@example.com");
        await RequestResetAsync("sam@example.com");
        Assert.Equal(1, identity.Messages.Count(AccountMessageKind.PasswordReset, "sam@example.com"));

        identity.Host.Clock.Advance(AccountPolicy.LinkCooldown);
        await RequestResetAsync("sam@example.com");
        Assert.Equal(2, identity.Messages.Count(AccountMessageKind.PasswordReset, "sam@example.com"));
    }

    [Fact]
    public async Task One_account_is_sent_at_most_one_confirmation_link_a_minute()
    {
        await identity.RegisterAsync("sam@example.com");

        await ResendAsync("sam@example.com");
        Assert.Equal(1, identity.Messages.Count(AccountMessageKind.EmailConfirmation, "sam@example.com"));

        identity.Host.Clock.Advance(AccountPolicy.LinkCooldown);
        await ResendAsync("sam@example.com");
        Assert.Equal(2, identity.Messages.Count(AccountMessageKind.EmailConfirmation, "sam@example.com"));
    }

    [Fact]
    public async Task A_confirmation_link_does_not_hold_back_a_reset_link()
    {
        await identity.ConfirmedAccountAsync("sam@example.com");

        await RequestResetAsync("sam@example.com");

        Assert.Equal(1, identity.Messages.Count(AccountMessageKind.PasswordReset, "sam@example.com"));
    }

    [Fact]
    public async Task Wrong_current_passwords_lock_the_account_as_wrong_sign_ins_do()
    {
        var accountId = await identity.ConfirmedAccountAsync("sam@example.com");

        for (var attempt = 0; attempt < AccountPolicy.MaxFailedSignInAttempts; attempt++)
        {
            identity.Caller.SignedIn(accountId);
            await identity.Accounts(accounts => accounts.ChangePasswordAsync(
                new ChangePasswordViewModel("a guess at the password", "a brand new passphrase"), CancellationToken.None));
        }

        Assert.Equal(AccountErrorCodes.SignInFailed, (await identity.SignInAsync("sam@example.com")).Error!.Code);

        identity.Caller.SignedIn(accountId);
        var locked = await identity.Accounts(accounts => accounts.ChangePasswordAsync(
            new ChangePasswordViewModel(IdentityHost.Password, "a brand new passphrase"), CancellationToken.None));
        Assert.Equal(AccountErrorCodes.PasswordChangeInvalid, locked.Error!.Code);
    }

    [Theory]
    [InlineData("Sam‮evil")]
    [InlineData("Sam​son")]
    [InlineData("Sam\u0007")]
    public async Task A_name_with_an_invisible_or_control_character_is_refused(string name)
    {
        var refused = await identity.RegisterAsync("sam@example.com", name: name);

        Assert.Equal(AccountErrorCodes.RegistrationInvalid, refused.Error!.Code);
        Assert.True(refused.Error.FieldErrors.ContainsKey("displayName"));
    }
}

/// <summary>The queue in front of the mail server, and the SMTP adapter's own decisions.</summary>
public sealed class AccountMessageDeliveryTests
{
    private static readonly AccountMessageOptions Options = new() { LinkBaseUrl = new Uri("https://pantrycooks.test/ignored/path") };

    [Fact]
    public async Task Sending_answers_at_once_and_the_mail_server_is_reached_behind_the_request()
    {
        var transport = new SlowTransport();
        var queue = new AccountMessageQueue(NullLogger<AccountMessageQueue>.Instance);
        using var sender = new AccountMessageSender(queue, transport);
        await sender.StartAsync(TestContext.Current.CancellationToken);

        var started = DateTime.UtcNow;
        Assert.True(await queue.SendAsync(AccountMessage.PasswordChanged(Guid.NewGuid(), "sam@example.com", "Sam"), TestContext.Current.CancellationToken));
        Assert.True(DateTime.UtcNow - started < SlowTransport.Delay / 2, "Queuing waited for the mail server.");

        Assert.True(await transport.Delivered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        await sender.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public void The_registered_gateway_is_the_queue_so_no_request_waits_on_smtp() =>
        Assert.IsType<AccountMessageQueue>(IdentityServices.Gateway());

    [Theory]
    [InlineData("Endpoint=smtp://localhost:1025", "localhost", 1025, SecureSocketOptions.StartTlsWhenAvailable)]
    [InlineData("Endpoint=smtp://mail.example:587;Username=relay;Password=secret", "mail.example", 587, SecureSocketOptions.StartTls)]
    [InlineData("Endpoint=smtps://mail.example;Username=relay;Password=secret", "mail.example", 465, SecureSocketOptions.SslOnConnect)]
    public void A_mail_server_with_credentials_is_only_reached_over_tls(string connection, string host, int port, SecureSocketOptions options)
    {
        var endpoint = SmtpEndpoint.Parse(connection)!;

        Assert.Equal((host, port, options), (endpoint.Host, endpoint.Port, endpoint.SocketOptions));
        Assert.DoesNotContain("secret", endpoint.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Endpoint=http://localhost:1025")]
    [InlineData("Host=localhost")]
    public void A_mail_connection_that_is_not_one_reads_as_not_configured(string? connection) =>
        Assert.Null(SmtpEndpoint.Parse(connection));

    [Fact]
    public void A_name_or_address_cannot_add_a_header_and_the_token_rides_in_the_fragment_of_the_configured_origin()
    {
        var message = AccountMessage.PasswordReset(Guid.NewGuid(), "sam@example.com", "Sam\r\nBcc: someone@evil.example", "tok/en+");

        using var mime = AccountMessageComposer.Compose(message, Options);

        Assert.Empty(mime.Bcc);
        Assert.Single(mime.To);
        var body = mime.TextBody;
        Assert.Contains("https://pantrycooks.test/app/account/reset-password#email=sam%40example.com&token=tok%2Fen%2B", body, StringComparison.Ordinal);
        Assert.DoesNotContain("ignored/path", body, StringComparison.Ordinal);
    }

    private sealed class SlowTransport : IAccountMessageTransport
    {
        public static readonly TimeSpan Delay = TimeSpan.FromSeconds(2);

        public TaskCompletionSource<bool> Delivered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<bool> SendAsync(AccountMessage message, CancellationToken cancellationToken)
        {
            await Task.Delay(Delay, cancellationToken);
            Delivered.TrySetResult(true);
            return true;
        }
    }

    /// <summary>Identity's own registration of account email, with a mail connection, and nothing else.</summary>
    private static class IdentityServices
    {
        public static IAccountMessageGateway Gateway()
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:mail"] = "Endpoint=smtp://localhost:1025",
                    ["AccountMessages:LinkBaseUrl"] = "https://pantrycooks.test",
                })
                .Build();
            var services = new ServiceCollection();
            services.AddLogging();
            IdentityDomain.AddAccountMessages(services, configuration);
            using var provider = services.BuildServiceProvider();
            return provider.GetRequiredService<IAccountMessageGateway>();
        }
    }
}

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Identity.Contracts;
using PantryCooks.Identity.Domain;
using PantryCooks.Identity.Domain.Gateways;
using PantryCooks.Identity.Domain.Managers.Consent;

namespace PantryCooks.Identity.Tests.Support;

/// <summary>
/// The Identity Api as it runs, in Development (so it serves its OpenAPI document), with three things swapped: its
/// context is on in-memory SQLite, email is recorded rather than sent, and the messaging host's background services
/// are left out, because there is no broker. Tokens are minted with <see cref="Tokens"/>, whose public key the
/// service is given exactly as the AppHost gives it the gateway's.
/// </summary>
public sealed class IdentityApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection connection = new("DataSource=:memory:");

    public TestGatewayTokens Tokens { get; } = new();

    public RecordingAccountMessages Messages { get; } = new();

    /// <summary>Everything the host logs, at every level.</summary>
    public RecordingLogs Logs { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        connection.Open();

        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:pantrycooks", "Server=unused.invalid;Database=unused;User Id=unused;Password=unused");
        builder.UseSetting("ConnectionStrings:messaging",
            "Endpoint=sb://unused.invalid;SharedAccessKeyName=unused;SharedAccessKey=unused;UseDevelopmentEmulator=true;");
        builder.UseSetting("GatewayToken:PublicKeyPem", Tokens.PublicKeyPem);
        builder.UseSetting("Idempotency:FingerprintKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        builder.UseSetting("AccountMessages:LinkBaseUrl", "https://localhost:7260");

        builder.ConfigureLogging(logging => logging
            .AddProvider(Logs)
            .AddFilter<RecordingLogs>(category: null, LogLevel.Trace));

        builder.ConfigureTestServices(services =>
        {
            // The outbox dispatcher and the consumer host need a broker; the route guard and everything else stay.
            foreach (var hosted in services
                .Where(descriptor => descriptor.ServiceType == typeof(IHostedService)
                    && (descriptor.ImplementationType?.Namespace ?? string.Empty).StartsWith("PantryCooks.BuildingBlocks.Messaging", StringComparison.Ordinal))
                .ToList())
            {
                services.Remove(hosted);
            }

            // The context's SQL Server registration, and everything that configures it, gives way to SQLite.
            foreach (var registration in services.Where(IsIdentityContextRegistration).ToList())
            {
                services.Remove(registration);
            }

            services.AddDbContext<IdentityDbContext>(options => options.UseSqlite(connection));

            services.RemoveAll<IAccountMessageGateway>();
            services.AddSingleton<IAccountMessageGateway>(Messages);
        });
    }

    private static bool IsIdentityContextRegistration(ServiceDescriptor descriptor) =>
        descriptor.ServiceType == typeof(IdentityDbContext)
        || descriptor.ServiceType == typeof(DbContextOptions<IdentityDbContext>)
        || descriptor.ServiceType == typeof(IDbContextOptionsConfiguration<IdentityDbContext>);

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IdentityDbContext>().Database.EnsureCreated();
        return host;
    }

    /// <summary>Signs up and confirms a new account over HTTP, as a person would; its id.</summary>
    public async Task<Guid> ConfirmedAccountAsync(string? email = null)
    {
        email ??= $"{Guid.NewGuid():N}@example.com";
        var cancel = Xunit.TestContext.Current.CancellationToken;
        using var anonymous = Anonymous();
        using var registered = await anonymous.PostAsJsonAsync("/api/v1/account/registrations",
            new { email, password = IdentityHost.Password, displayName = "Sam" }, cancel);
        var link = Messages.Last(AccountMessageKind.EmailConfirmation, email);
        using var confirmed = await anonymous.PostAsJsonAsync("/api/v1/account/email-confirmations",
            new { email, token = link.Token }, cancel);
        Xunit.Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        return link.AccountId;
    }

    /// <summary>The account answers one purpose over HTTP, under its current wording.</summary>
    public async Task DecideAsync(Guid accountId, string purpose, bool granted, string source = ConsentPurposes.FromSettings)
    {
        using var user = AsUser(accountId);
        using var answered = await user.PutAsJsonAsync("/api/v1/me/consent",
            new { source, decisions = new[] { new { purpose, version = ConsentPurposes.Find(purpose)!.Version, granted } } },
            Xunit.TestContext.Current.CancellationToken);
        Xunit.Assert.Equal(HttpStatusCode.OK, answered.StatusCode);
    }

    /// <summary>A client with no token: what reaches the service for a visitor who is not signed in.</summary>
    public HttpClient Anonymous() => CreateClient();

    /// <summary>A client carrying a user token for this account, as the gateway would attach it.</summary>
    public HttpClient AsUser(Guid accountId) =>
        WithToken(Tokens.User(IdentityService.Name, accountId.ToString(), DateTimeOffset.UtcNow));

    /// <summary>A client carrying a service token from <paramref name="caller"/>.</summary>
    public HttpClient AsService(string caller, Guid? onBehalfOf = null) =>
        WithToken(Tokens.Service(IdentityService.Name, caller, DateTimeOffset.UtcNow, onBehalfOf?.ToString()));

    private HttpClient WithToken(string token)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            connection.Dispose();
            Tokens.Dispose();
            Logs.Dispose();
        }
    }
}

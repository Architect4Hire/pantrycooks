using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Analytics;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.BuildingBlocks.Tests.Fixtures;

namespace PantryCooks.BuildingBlocks.Tests.Analytics;

/// <summary>
/// What a recorded event becomes in the service's own store (RP.0.11): whether it names the account, what the row
/// holds, that a request never waits on it, and that the person is dropped at the retention while the count stays.
/// </summary>
public class AnalyticsRecordingTests
{
    /// <param name="erases">
    /// Whether this service declares that it erases an account's rows, and so may name one (PC-82). True here for
    /// everything but the test that proves a service which has not declared it names nobody.
    /// </param>
    private static Task<ServiceTestHost<WidgetsDbContext>> HostAsync(
        FakeCaller caller, Action<AnalyticsOptions>? options = null, bool erases = true) =>
        ServiceTestHost<WidgetsDbContext>.CreateAsync(WidgetsHost.ServiceName, services =>
        {
            services.AddSingleton<ICurrentCaller>(caller);
            if (erases)
            {
                services.ErasesAnalyticsAccounts();
            }

            if (options is not null)
            {
                services.Configure(options);
            }
        });

    private static Task RecordViewAsync(ServiceTestHost<WidgetsDbContext> host, Guid recipeId) =>
        host.InScopeAsync(provider =>
        {
            provider.GetRequiredService<IAnalyticsLog>().Record(AnalyticsEventNames.RecipeViewed, fields => fields
                .Id("recipeId", recipeId)
                .Choice("surface", AnalyticsSurfaces.RecipePage)
                .Choice("arrivedFrom", "search"));
            return Task.CompletedTask;
        });

    /// <summary>
    /// Consent on: the row names the account, and carries the event, its version, the service and the trace —
    /// and the ids and counts of the catalogue's fields, nothing else.
    /// </summary>
    [Fact]
    public async Task With_consent_the_row_names_the_account()
    {
        var account = Guid.NewGuid();
        var recipeId = Guid.NewGuid();
        await using var host = await HostAsync(FakeCaller.User(account, analyticsConsent: true));

        await RecordViewAsync(host, recipeId);
        Assert.Equal(1, await host.WriteAnalyticsAsync());

        var row = Assert.Single(await host.AnalyticsAsync());
        Assert.Equal(AnalyticsEventNames.RecipeViewed, row.EventName);
        Assert.Equal(1, row.Version);
        Assert.Equal(WidgetsHost.ServiceName, row.Service);
        Assert.Equal(account, row.AccountId);
        Assert.Equal(host.Clock.UtcNow, row.OccurredAt);

        // The server's own handle for the request: sixteen hex characters, made here.
        Assert.Matches("^[0-9a-f]{16}$", row.SpanId);

        var fields = JsonDocument.Parse(row.Fields).RootElement;
        Assert.Equal(recipeId.ToString("D"), fields.GetProperty("recipeId").GetString());
        Assert.Equal("recipe-page", fields.GetProperty("surface").GetString());
        Assert.Equal(3, fields.EnumerateObject().Count());
    }

    /// <summary>
    /// The restriction RP.0.11 states: no consent means anonymous counts only. The event is still counted — a
    /// visitor's view is a view — but nothing in the row says whose it was.
    /// </summary>
    [Theory]
    [MemberData(nameof(CallersWithoutConsent))]
    public async Task Without_consent_nothing_in_the_row_identifies_anyone(string which, FakeCaller caller)
    {
        Assert.NotEmpty(which);
        await using var host = await HostAsync(caller);

        await RecordViewAsync(host, Guid.NewGuid());
        await host.WriteAnalyticsAsync();

        var row = Assert.Single(await host.AnalyticsAsync());
        Assert.Null(row.AccountId);

        // And nowhere else in the row either: a service acting for an account does not smuggle it into the fields.
        if (caller.AccountId is { } account)
        {
            Assert.DoesNotContain(account, row.Fields, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(account, row.SpanId, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static TheoryData<string, FakeCaller> CallersWithoutConsent()
    {
        var account = Guid.NewGuid();
        return new TheoryData<string, FakeCaller>
        {
            // Signed in, consent denied or never answered: the gateway stamps no claim.
            { "a signed-in account that did not consent", FakeCaller.User(account, analyticsConsent: false) },
            { "a visitor who is not signed in", FakeCaller.Anonymous() },

            // A service token carries no consent claim, even when it acts for an account: a consumer, a job or a
            // worker records the action without naming anyone.
            { "a service acting for an account", FakeCaller.Service("search", account) },
            { "a service acting as itself", FakeCaller.Service("search") },
        };
    }

    /// <summary>
    /// A service that has not declared it erases an account's rows names nobody, whatever the person consented to
    /// (PC-82): a row naming an account nobody erases would outlive the account.
    /// </summary>
    [Fact]
    public async Task A_service_that_does_not_erase_names_nobody_even_with_consent()
    {
        var account = Guid.NewGuid();
        await using var host = await HostAsync(FakeCaller.User(account, analyticsConsent: true), erases: false);

        await RecordViewAsync(host, Guid.NewGuid());
        await host.WriteAnalyticsAsync();

        var row = Assert.Single(await host.AnalyticsAsync());
        Assert.Null(row.AccountId);
    }

    /// <summary>
    /// The gateway lets a caller choose its own <c>X-Correlation-Id</c>, and a caller can choose a trace id with
    /// <c>traceparent</c>. Neither reaches a row: either would be characters of the caller's own in a store that
    /// holds no text, and the same value sent twice would be an identifier for a visitor who is not signed in
    /// (PC-83).
    /// </summary>
    [Fact]
    public async Task A_correlation_id_the_caller_chose_never_reaches_a_row()
    {
        const string Chosen = "visitor-tracking-id-42";
        await using var host = await ServiceTestHost<WidgetsDbContext>.CreateAsync(WidgetsHost.ServiceName, services =>
        {
            services.AddSingleton<ICurrentCaller>(FakeCaller.Anonymous());
            services.AddSingleton<IHttpContextAccessor>(new RequestWithCorrelationId(Chosen));
        });

        await RecordViewAsync(host, Guid.NewGuid());
        await RecordViewAsync(host, Guid.NewGuid());
        await host.WriteAnalyticsAsync();

        var rows = await host.AnalyticsAsync();
        Assert.All(rows, row =>
        {
            Assert.DoesNotContain(Chosen, row.SpanId, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(Chosen, row.Fields, StringComparison.OrdinalIgnoreCase);
            Assert.Matches("^[0-9a-f]{16}$", row.SpanId);
        });

        // And it is per request, so two rows of one visitor are not tied together by it either.
        Assert.Equal(2, rows.Select(row => row.SpanId).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public async Task A_full_buffer_drops_events_and_counts_them_rather_than_making_a_request_wait()
    {
        await using var host = await HostAsync(FakeCaller.Anonymous(), options => options.BufferCapacity = 3);

        for (var view = 0; view < 10; view++)
        {
            await RecordViewAsync(host, Guid.NewGuid());
        }

        Assert.Equal(7, host.AnalyticsDropped);
        Assert.Equal(3, await host.WriteAnalyticsAsync());
        Assert.Equal(3, (await host.AnalyticsAsync()).Count);
    }

    [Fact]
    public async Task Switched_off_it_still_holds_a_call_site_to_the_catalogue_and_writes_nothing()
    {
        await using var host = await HostAsync(FakeCaller.Anonymous(), options => options.Enabled = false);

        await RecordViewAsync(host, Guid.NewGuid());
        await Assert.ThrowsAsync<AnalyticsContractException>(() => host.InScopeAsync(provider =>
        {
            provider.GetRequiredService<IAnalyticsLog>().Record(AnalyticsEventNames.RecipeViewed);
            return Task.CompletedTask;
        }));

        Assert.Equal(0, await host.WriteAnalyticsAsync());
        Assert.Empty(await host.AnalyticsAsync());
    }

    /// <summary>
    /// The account is dropped at <see cref="AnalyticsOptions.SubjectRetention"/>, which leaves the count and takes
    /// the person away; the row itself goes at <see cref="AnalyticsOptions.RowRetention"/>.
    /// </summary>
    [Fact]
    public async Task The_sweep_drops_the_account_first_and_the_row_later()
    {
        var account = Guid.NewGuid();
        await using var host = await HostAsync(FakeCaller.User(account, analyticsConsent: true), options =>
        {
            options.SubjectRetention = TimeSpan.FromDays(90);
            options.RowRetention = TimeSpan.FromDays(400);
        });

        await RecordViewAsync(host, Guid.NewGuid());
        await host.WriteAnalyticsAsync();

        host.Clock.Advance(TimeSpan.FromDays(89));
        Assert.Equal(new AnalyticsSweepResult(0, 0), await host.SweepAnalyticsAsync());
        Assert.Equal(account, Assert.Single(await host.AnalyticsAsync()).AccountId);

        host.Clock.Advance(TimeSpan.FromDays(2));
        Assert.Equal(new AnalyticsSweepResult(1, 0), await host.SweepAnalyticsAsync());
        Assert.Null(Assert.Single(await host.AnalyticsAsync()).AccountId);

        host.Clock.Advance(TimeSpan.FromDays(310));
        Assert.Equal(new AnalyticsSweepResult(0, 1), await host.SweepAnalyticsAsync());
        Assert.Empty(await host.AnalyticsAsync());
    }

    [Fact]
    public async Task One_pass_writes_every_waiting_event_in_the_order_it_was_recorded()
    {
        await using var host = await HostAsync(FakeCaller.Anonymous());

        for (var view = 0; view < 5; view++)
        {
            await RecordViewAsync(host, Guid.NewGuid());
            host.Clock.Advance(TimeSpan.FromSeconds(1));
        }

        Assert.Equal(5, await host.WriteAnalyticsAsync());
        var rows = await host.AnalyticsAsync();
        Assert.Equal(rows.OrderBy(row => row.OccurredAt).Select(row => row.Id), rows.Select(row => row.Id));
        Assert.Equal(0, host.AnalyticsDropped);
    }
}

/// <summary>A request carrying the correlation id a caller chose, as the gateway forwards it.</summary>
internal sealed class RequestWithCorrelationId : IHttpContextAccessor
{
    public RequestWithCorrelationId(string correlationId)
    {
        var context = new DefaultHttpContext();
        context.Request.Headers[MessageCorrelation.CorrelationHeader] = correlationId;
        HttpContext = context;
    }

    public HttpContext? HttpContext { get; set; }
}

/// <summary>Who the request is from, as the gateway's validated token would say it (<c>ICurrentCaller</c>).</summary>
public sealed record FakeCaller(string? AccountId, string? ServiceName, bool IsUser, bool IsService, bool HasAnalyticsConsent)
    : ICurrentCaller
{
    /// <summary>The platform roles the token carries (RP.3.1); none unless a test gives some.</summary>
    public IReadOnlyList<string> PlatformRoles { get; init; } = [];

    public static FakeCaller User(Guid accountId, bool analyticsConsent) =>
        new(accountId.ToString(), null, IsUser: true, IsService: false, analyticsConsent);

    /// <summary>A signed-in account holding <paramref name="roles"/>, as a staff session does.</summary>
    public static FakeCaller Staff(Guid accountId, params string[] roles) =>
        new(accountId.ToString(), null, IsUser: true, IsService: false, HasAnalyticsConsent: false) { PlatformRoles = roles };

    public static FakeCaller Service(string name, Guid? onBehalfOf = null) =>
        new(onBehalfOf?.ToString(), name, IsUser: false, IsService: true, HasAnalyticsConsent: false);

    public static FakeCaller Anonymous() => new(null, null, IsUser: false, IsService: false, HasAnalyticsConsent: false);
}

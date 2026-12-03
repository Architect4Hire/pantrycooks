using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Analytics;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.BuildingBlocks.Tests.Fixtures;

namespace PantryCooks.BuildingBlocks.Tests.Analytics;

/// <summary>
/// The retention sweep as the running service does it (RP.0.11, PC-80): it runs when the host starts, not only
/// after six hours of uptime, so a host that restarts often still keeps its promises; and it works in bounded
/// batches, so a long-neglected table is cleared in steps rather than in one statement.
/// </summary>
public class AnalyticsSweepTests
{
    private static Task<ServiceTestHost<WidgetsDbContext>> HostAsync(Guid account, Action<AnalyticsOptions>? options = null) =>
        ServiceTestHost<WidgetsDbContext>.CreateAsync(WidgetsHost.ServiceName, services =>
        {
            services.AddSingleton<ICurrentCaller>(FakeCaller.User(account, analyticsConsent: true));
            services.ErasesAnalyticsAccounts();
            services.Configure<AnalyticsOptions>(configured =>
            {
                configured.SubjectRetention = TimeSpan.FromDays(90);
                configured.RowRetention = TimeSpan.FromDays(400);
                options?.Invoke(configured);
            });
        });

    private static Task RecordAsync(ServiceTestHost<WidgetsDbContext> host, int count)
    {
        for (var view = 0; view < count; view++)
        {
            host.InScopeAsync(provider =>
            {
                provider.GetRequiredService<IAnalyticsLog>().Record(AnalyticsEventNames.RecipeViewed, fields => fields
                    .Id("recipeId", Guid.NewGuid())
                    .Choice("surface", AnalyticsSurfaces.RecipePage));
                return Task.CompletedTask;
            }).GetAwaiter().GetResult();
        }

        return host.WriteAnalyticsAsync();
    }

    /// <summary>
    /// The blocker the review found: with the sweep put off until the interval had passed, a host that restarts
    /// more often than that never anonymised or deleted anything.
    /// </summary>
    [Fact]
    public async Task A_host_that_has_just_started_sweeps_without_waiting_for_the_interval()
    {
        var account = Guid.NewGuid();
        await using var host = await HostAsync(account, options => options.SweepInterval = TimeSpan.FromHours(6));
        await RecordAsync(host, 1);
        Assert.Equal(account, Assert.Single(await host.AnalyticsAsync()).AccountId);

        host.Clock.Advance(TimeSpan.FromDays(100));
        using var writer = Service(host);
        await writer.StartAsync(CancellationToken.None);

        try
        {
            await WaitForAsync(async () => Assert.Single(await host.AnalyticsAsync()).AccountId is null);
        }
        finally
        {
            await writer.StopAsync(CancellationToken.None);
        }

        Assert.Null(Assert.Single(await host.AnalyticsAsync()).AccountId);
    }

    [Fact]
    public async Task The_sweep_works_in_bounded_batches_and_leaves_the_rest_to_the_next_pass()
    {
        var account = Guid.NewGuid();
        await using var host = await HostAsync(account, options =>
        {
            options.SweepBatchSize = 2;
            options.SweepBatchesPerPass = 2;
        });

        await RecordAsync(host, 10);
        host.Clock.Advance(TimeSpan.FromDays(100));

        // Four of the ten: two batches of two.
        Assert.Equal(new AnalyticsSweepResult(4, 0), await host.SweepAnalyticsAsync());
        Assert.Equal(6, (await host.AnalyticsAsync()).Count(row => row.AccountId == account));

        Assert.Equal(new AnalyticsSweepResult(4, 0), await host.SweepAnalyticsAsync());
        Assert.Equal(new AnalyticsSweepResult(2, 0), await host.SweepAnalyticsAsync());
        Assert.DoesNotContain(await host.AnalyticsAsync(), row => row.AccountId is not null);

        // And the rows themselves, once they are past their own retention.
        host.Clock.Advance(TimeSpan.FromDays(400));
        var deleted = 0;
        for (var pass = 0; pass < 5; pass++)
        {
            deleted += (await host.SweepAnalyticsAsync()).Deleted;
        }

        Assert.Equal(10, deleted);
        Assert.Empty(await host.AnalyticsAsync());
    }

    private static AnalyticsWriterService Service(ServiceTestHost<WidgetsDbContext> host) =>
        new(host.Services.GetRequiredService<AnalyticsWriter>(),
            host.Services.GetRequiredService<AnalyticsBuffer>(),
            host.Services.GetRequiredService<IOptions<AnalyticsOptions>>(),
            host.Services.GetRequiredService<ILogger<AnalyticsWriterService>>());

    private static async Task WaitForAsync(Func<Task<bool>> until)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (await until())
            {
                return;
            }

            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        Assert.Fail("The sweep did not run within five seconds of the host starting.");
    }
}

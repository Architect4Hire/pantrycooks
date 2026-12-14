using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.Ai.Domain;
using PantryCooks.Ai.Domain.Data;
using PantryCooks.Ai.Domain.Managers;
using PantryCooks.Ai.Domain.Managers.Metering;
using PantryCooks.Ai.Domain.Managers.Tasks;
using PantryCooks.Ai.Tests.Support;

namespace PantryCooks.Ai.Tests.Metering;

/// <summary>
/// What a finished run is charged, in the cases where the hold and the run disagree about how long the run took
/// (RP.3.3, from the architecture review).
/// </summary>
public class SettlementTests
{
    private static readonly Guid Cook = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    [Theory]
    [InlineData(AiHoldStatus.Held)]
    [InlineData(AiHoldStatus.Expired)]
    public async Task A_finished_run_charges_its_period_whether_or_not_its_hold_was_still_standing(AiHoldStatus status)
    {
        // The case the architecture review found: a run that outlived its own lease has had its reservation released
        // by the sweep, and settling only a standing hold dropped the charge for every call that run made — the
        // account spent a provider's money and its allowance recorded nothing. A run can outlive ten minutes: three
        // transport attempts at a minute each, twice over, plus backoff.
        //
        // Driven at the data layer rather than through a run, because an end-to-end arrangement cannot reach it: the
        // run's own scope has the hold tracked as Held from admission, so writing Expired from another scope changes
        // nothing it reads. An earlier version of this test passed with the fix taken out for exactly that reason.
        await using var host = await AiHost.CreateAsync();

        await host.Host.InScopeAsync(async provider =>
        {
            using var acting = provider.GetRequiredService<IAiAccountContext>().ActFor(Cook);

            var context = provider.GetRequiredService<AiDbContext>();
            var data = provider.GetRequiredService<IAiDataLayer>();

            var period = new AiAllowancePeriod
            {
                Id = Guid.CreateVersion7(),
                AccountId = Cook,
                StartsAt = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero),
                EndsAt = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero),
                Allowance = 1_000m,
                Unit = AiQuotaUnit.Credits,
                // A standing hold still reserves; a swept one gave its reservation back when it was swept.
                Held = status is AiHoldStatus.Held ? 20m : 0m,
                Spent = 0m,
                OpenedAt = host.Host.Clock.UtcNow,
                Version = 1,
            };

            var task = new AiTask
            {
                Id = Guid.CreateVersion7(),
                AccountId = Cook,
                Kind = TestTaskHandler.TaskKind,
                RequestedByService = "community",
                Status = AiTaskStatus.Completed,
                RequestedAt = host.Host.Clock.UtcNow,
                CompletedAt = host.Host.Clock.UtcNow,
                CorrelationId = Guid.CreateVersion7(),
                Version = 1,
            };

            var hold = new AiHold
            {
                Id = Guid.CreateVersion7(),
                AccountId = Cook,
                TaskId = task.Id,
                PeriodId = period.Id,
                Estimate = 20m,
                Status = status,
                TakenAt = host.Host.Clock.UtcNow,
                ExpiresAt = host.Host.Clock.UtcNow.AddMinutes(10),
                Version = 1,
            };

            context.AllowancePeriods.Add(period);
            context.Tasks.Add(task);
            context.Holds.Add(hold);
            await context.SaveChangesAsync();

            await data.FinishAsync(
                new AiRunCompletion(task, [], hold.Id, Charge: 14m, Completed: true, null, IsRetryable: false),
                CancellationToken.None);

            var settled = await context.AllowancePeriods.AsNoTracking().SingleAsync(row => row.Id == period.Id);
            var resolved = await context.Holds.AsNoTracking().SingleAsync(row => row.Id == hold.Id);

            // The charge lands either way. What the hold's status decides is only whether a reservation goes back —
            // and taking a swept hold's reservation off twice would credit allowance it never reserved.
            Assert.Equal(14m, settled.Spent);
            Assert.Equal(0m, settled.Held);
            Assert.Equal(AiHoldStatus.Settled, resolved.Status);
            Assert.Equal(14m, resolved.Settled);
        });
    }

    [Fact]
    public async Task An_attempt_the_provider_answered_badly_is_charged()
    {
        await using var host = await AiHost.CreateAsync(withCapability: true);

        // The other side of the same line: the provider answered, so the call was made and is charged, however
        // unusable the answer was.
        host.Provider.Answers("not json").Answers("still not json");

        await host.RunAsync(Guid.CreateVersion7(), TestTaskHandler.TaskKind, Cook);

        var spent = await host.ForAccountAsync(Cook, async context =>
            await context.AllowancePeriods.AsNoTracking().Select(period => period.Spent).SingleAsync());

        Assert.Equal(20m, spent);
    }

    [Fact]
    public async Task A_run_refused_before_the_provider_costs_nothing()
    {
        await using var host = await AiHost.CreateAsync();

        await host.RunAsync(Guid.CreateVersion7(), "moderation.score", Cook);

        // No capability, so no hold and no call. Nothing is charged and no period is even opened for it.
        Assert.Empty(await host.ForAccountAsync(Cook, async context =>
            await context.CallRecords.AsNoTracking().ToListAsync()));
    }

    private static string Document(string answer) =>
        JsonSerializer.Serialize(new
        {
            schemaVersion = TestTaskHandler.SchemaVersion,
            answer,
            warnings = Array.Empty<object>(),
        });
}

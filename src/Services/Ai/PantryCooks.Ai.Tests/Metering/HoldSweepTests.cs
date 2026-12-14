using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PantryCooks.Ai.Domain.Managers.Metering;
using PantryCooks.Ai.Tests.Support;

namespace PantryCooks.Ai.Tests.Metering;

/// <summary>
/// The hold-expiry sweep (RP.3.3): a run whose worker died leaves a hold, and the sweep is what makes that crash cost
/// the account nothing.
/// </summary>
public class HoldSweepTests
{
    private static readonly Guid Cook = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    [Fact]
    public async Task A_hold_whose_lease_has_lapsed_is_released_and_its_reservation_goes_back()
    {
        await using var host = await AiHost.CreateAsync();

        var period = await OpenPeriodAsync(host);
        await AddStandingHoldAsync(host, period, estimate: 20m);

        // Before the lease lapses, the sweep leaves it alone: a run in flight has not abandoned anything.
        Assert.Equal(0, await host.SweepAsync());

        host.Host.Clock.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal(1, await host.SweepAsync());

        var after = await host.ForAccountAsync(Cook, async context => new
        {
            Hold = await context.Holds.AsNoTracking().Select(hold => hold.Status).SingleAsync(),
            Held = await context.AllowancePeriods.AsNoTracking().Select(row => row.Held).SingleAsync(),
            Spent = await context.AllowancePeriods.AsNoTracking().Select(row => row.Spent).SingleAsync(),
        });

        // Marked Expired rather than Released: a period full of these tells an operator that workers are dying
        // mid-run, which is a different thing from runs that were cancelled.
        Assert.Equal(AiHoldStatus.Expired, after.Hold);
        Assert.Equal(0m, after.Held);

        // Nothing is charged for a call nobody can show was made.
        Assert.Equal(0m, after.Spent);
    }

    [Fact]
    public async Task An_account_refused_for_a_stale_hold_can_spend_again_once_it_is_released()
    {
        await using var host = await AiHost.CreateAsync(
            withCapability: true, settings: options => options.DefaultAllowance = 20m);

        var period = await OpenPeriodAsync(host, allowance: 20m);
        await AddStandingHoldAsync(host, period, estimate: 20m);

        // The whole allowance is reserved by a run that is never coming back.
        var refused = Guid.CreateVersion7();
        await host.RunAsync(refused, TestTaskHandler.TaskKind, Cook);
        Assert.Equal(
            Domain.Managers.AiErrorCodes.AllowanceExhausted,
            await FailureReasonAsync(host, refused));

        host.Host.Clock.Advance(TimeSpan.FromMinutes(11));
        await host.SweepAsync();

        host.Provider.Answers(Document("Fine."));
        var admitted = Guid.CreateVersion7();
        await host.RunAsync(admitted, TestTaskHandler.TaskKind, Cook);

        // Without the sweep this account would be refused work it plainly has allowance for, for up to a month, with
        // nothing on any screen to explain why.
        Assert.Null(await FailureReasonAsync(host, admitted));
    }

    [Fact]
    public async Task A_settled_hold_is_left_alone_however_long_ago_it_was_taken()
    {
        await using var host = await AiHost.CreateAsync(withCapability: true);
        host.Provider.Answers(Document("Fine."));

        await host.RunAsync(Guid.CreateVersion7(), TestTaskHandler.TaskKind, Cook);

        host.Host.Clock.Advance(TimeSpan.FromDays(2));

        Assert.Equal(0, await host.SweepAsync());

        var status = await host.ForAccountAsync(Cook, async context =>
            await context.Holds.AsNoTracking().Select(hold => hold.Status).SingleAsync());

        Assert.Equal(AiHoldStatus.Settled, status);
    }

    [Fact]
    public async Task The_sweep_reads_identifiers_before_it_reads_anything_of_an_account()
    {
        // The exemption's whole justification (.claude/rules/tenancy.md, "Persistence"): the sweep acts as the
        // service and has no account of its own, so the filter would answer nothing. It asks which accounts hold a
        // lapsed hold — ids and nothing else — and then acts for each through the ordinary filtered path.
        await using var host = await AiHost.CreateAsync();

        var period = await OpenPeriodAsync(host);
        await AddStandingHoldAsync(host, period, estimate: 20m);
        host.Host.Clock.Advance(TimeSpan.FromMinutes(11));

        // Nobody is signed in and the caller is the service, which is exactly how the Worker runs it.
        host.Caller.AsService("ai");

        Assert.Equal(1, await host.SweepAsync());
    }

    private static string Document(string answer) =>
        JsonSerializer.Serialize(new
        {
            schemaVersion = TestTaskHandler.SchemaVersion,
            answer,
            warnings = Array.Empty<object>(),
        });

    private static Task<string?> FailureReasonAsync(AiHost host, Guid taskId) =>
        host.ForAccountAsync(Cook, async context => await context.Tasks.AsNoTracking()
            .Where(task => task.Id == taskId)
            .Select(task => task.FailureReason)
            .SingleAsync());

    private static Task<Guid> OpenPeriodAsync(AiHost host, decimal allowance = 1_000m) =>
        host.ForAccountAsync(Cook, async context =>
        {
            var period = new AiAllowancePeriod
            {
                Id = Guid.CreateVersion7(),
                AccountId = Cook,
                StartsAt = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero),
                EndsAt = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero),
                Allowance = allowance,
                Unit = AiQuotaUnit.Credits,
                OpenedAt = host.Host.Clock.UtcNow,
                Version = 1,
            };

            context.AllowancePeriods.Add(period);
            await context.SaveChangesAsync();
            return period.Id;
        });

    /// <summary>A hold a worker took and never came back to settle.</summary>
    private static Task AddStandingHoldAsync(AiHost host, Guid periodId, decimal estimate) =>
        host.ForAccountAsync(Cook, async context =>
        {
            context.Holds.Add(new AiHold
            {
                Id = Guid.CreateVersion7(),
                AccountId = Cook,
                TaskId = Guid.CreateVersion7(),
                PeriodId = periodId,
                Estimate = estimate,
                Status = AiHoldStatus.Held,
                TakenAt = host.Host.Clock.UtcNow,
                ExpiresAt = host.Host.Clock.UtcNow.AddMinutes(10),
                Version = 1,
            });

            var period = await context.AllowancePeriods.SingleAsync(row => row.Id == periodId);
            period.Held += estimate;
            period.Version++;

            await context.SaveChangesAsync();
            return true;
        });
}

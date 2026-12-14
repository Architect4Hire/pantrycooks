using PantryCooks.Ai.Domain.Managers.Metering;

namespace PantryCooks.Ai.Tests.Metering;

/// <summary>
/// Where an allowance period's boundaries fall (RP.3.3): pure arithmetic over an instant, a length, an anchor and a
/// zone.
/// </summary>
public class AllowancePeriodTests
{
    [Fact]
    public void A_monthly_period_runs_from_its_anchor_day_to_the_same_day_next_month()
    {
        var (startsAt, endsAt) = AiQuotaPeriodCalculator.Period(
            new DateTimeOffset(2026, 12, 14, 16, 0, 0, TimeSpan.Zero), AiQuotaPeriodLength.Monthly, 1, "Etc/UTC");

        Assert.Equal(new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero), startsAt);
        Assert.Equal(new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero), endsAt);
    }

    [Fact]
    public void Before_the_anchor_day_the_period_began_last_month()
    {
        var (startsAt, endsAt) = AiQuotaPeriodCalculator.Period(
            new DateTimeOffset(2027, 1, 3, 9, 0, 0, TimeSpan.Zero), AiQuotaPeriodLength.Monthly, 15, "Etc/UTC");

        Assert.Equal(new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero), startsAt);
        Assert.Equal(new DateTimeOffset(2027, 1, 15, 0, 0, 0, TimeSpan.Zero), endsAt);
    }

    [Fact]
    public void A_monthly_anchor_past_the_28th_is_clamped_so_no_month_is_skipped()
    {
        // The 31st would roll on different dates in different months and skip February entirely, which is a calendar
        // bug rather than a policy. Configuration that asks for one is refused at startup; this is the floor under it.
        var (startsAt, _) = AiQuotaPeriodCalculator.Period(
            new DateTimeOffset(2027, 2, 28, 12, 0, 0, TimeSpan.Zero), AiQuotaPeriodLength.Monthly, 31, "Etc/UTC");

        Assert.Equal(28, startsAt.Day);
    }

    [Fact]
    public void A_weekly_period_starts_on_its_anchor_weekday()
    {
        // 14 December 2026 is a Monday.
        var (startsAt, endsAt) = AiQuotaPeriodCalculator.Period(
            new DateTimeOffset(2026, 12, 17, 23, 0, 0, TimeSpan.Zero),
            AiQuotaPeriodLength.Weekly,
            (int)DayOfWeek.Monday,
            "Etc/UTC");

        Assert.Equal(new DateTimeOffset(2026, 12, 14, 0, 0, 0, TimeSpan.Zero), startsAt);
        Assert.Equal(new DateTimeOffset(2026, 12, 21, 0, 0, 0, TimeSpan.Zero), endsAt);
    }

    [Fact]
    public void A_daily_period_is_one_local_day()
    {
        var (startsAt, endsAt) = AiQuotaPeriodCalculator.Period(
            new DateTimeOffset(2026, 12, 14, 16, 0, 0, TimeSpan.Zero), AiQuotaPeriodLength.Daily, 0, "Etc/UTC");

        Assert.Equal(TimeSpan.FromDays(1), endsAt - startsAt);
    }

    [Fact]
    public void A_zone_decides_which_local_day_a_boundary_falls_on()
    {
        // 16:00 UTC on 14 December is already the 15th in Auckland, so the period there has already rolled.
        var auckland = AiQuotaPeriodCalculator.Period(
            new DateTimeOffset(2026, 12, 14, 16, 0, 0, TimeSpan.Zero),
            AiQuotaPeriodLength.Daily,
            0,
            "Pacific/Auckland");

        var utc = AiQuotaPeriodCalculator.Period(
            new DateTimeOffset(2026, 12, 14, 16, 0, 0, TimeSpan.Zero), AiQuotaPeriodLength.Daily, 0, "Etc/UTC");

        Assert.NotEqual(utc.StartsAt, auckland.StartsAt);
    }

    [Fact]
    public void A_local_midnight_that_does_not_exist_moves_forward_rather_than_throwing()
    {
        // Summer time begins in Santiago at midnight, so the first instant of that day never happens. A period
        // boundary is bookkeeping; refusing to open one because a clock jumped would stop a cook using the product.
        var (startsAt, _) = AiQuotaPeriodCalculator.Period(
            new DateTimeOffset(2027, 9, 5, 12, 0, 0, TimeSpan.Zero),
            AiQuotaPeriodLength.Daily,
            0,
            "America/Santiago");

        Assert.True(startsAt < new DateTimeOffset(2027, 9, 5, 12, 0, 0, TimeSpan.Zero));
    }

    [Theory]
    [InlineData("Etc/UTC", true)]
    [InlineData("Europe/London", true)]
    [InlineData("Nowhere/Invented", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void A_zone_is_checked_before_a_period_is_opened_with_it(string? zone, bool known) =>
        Assert.Equal(known, AiQuotaPeriodCalculator.IsKnownTimeZone(zone));

    [Fact]
    public void A_period_with_no_declared_length_is_a_programming_error() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => AiQuotaPeriodCalculator.Period(
            DateTimeOffset.UnixEpoch, AiQuotaPeriodLength.Unspecified, 1, "Etc/UTC"));
}

/// <summary>What one provider attempt costs the period it was admitted to (RP.3.3).</summary>
public class AiCallChargeTests
{
    private static AiQuotaOptions Options()
    {
        var options = new AiQuotaOptions { DefaultTaskEstimate = 10m, EstimatedCallsPerRun = 2, TokensPerCredit = 1_000m };
        options.ModelRates["fake-model"] = new AiQuotaModelRate(300m, 1_200m);
        options.TaskEstimates["test.cheap"] = 2m;
        return options;
    }

    [Fact]
    public void Reported_usage_is_weighted_by_the_models_own_rate()
    {
        var charge = AiCallCharges.For(Options(), AiQuotaUnit.Credits, "test.anything", "fake-model", 1_000_000, 500_000);

        // Output tokens cost several times input tokens, which a cook neither sees nor chooses. 300 + 600 credits.
        Assert.Equal(900m, charge.Charged);
        Assert.False(charge.FromEstimate);
    }

    [Fact]
    public void A_provider_that_reported_no_usage_is_charged_the_estimate_rather_than_nothing()
    {
        var charge = AiCallCharges.For(Options(), AiQuotaUnit.Credits, "test.anything", "fake-model", null, null);

        // A call was made and a provider will bill for it. An unknown cost is not a free one.
        Assert.Equal(10m, charge.Charged);
        Assert.True(charge.FromEstimate);
    }

    [Fact]
    public void A_model_nobody_rated_is_charged_the_estimate_and_says_so()
    {
        var charge = AiCallCharges.For(Options(), AiQuotaUnit.Credits, "test.anything", "some-new-model", 500, 500);

        Assert.Equal(10m, charge.Charged);
        Assert.True(charge.FromEstimate);
    }

    [Fact]
    public void A_capabilitys_own_estimate_wins_over_the_default()
    {
        Assert.Equal(2m, AiCallCharges.Estimate(Options(), AiQuotaUnit.Credits, "test.cheap"));
        Assert.Equal(10m, AiCallCharges.Estimate(Options(), AiQuotaUnit.Credits, "test.anything"));
    }

    [Fact]
    public void A_token_denominated_period_charges_the_tokens_themselves()
    {
        var charge = AiCallCharges.For(Options(), AiQuotaUnit.Tokens, "test.anything", "fake-model", 400, 100);

        // Already the unit: no rate table to miss and no weighting to apply — with every caveat the unit's own
        // remarks carry.
        Assert.Equal(500m, charge.Charged);
        Assert.False(charge.FromEstimate);
    }

    [Fact]
    public void The_hold_covers_every_call_a_run_may_make()
    {
        // One ask plus one correction. Admitting for one call while permitting two is admitting past the allowance by
        // construction.
        Assert.Equal(20m, AiCallCharges.Hold(Options(), AiQuotaUnit.Credits, "test.anything"));
    }

    [Fact]
    public void An_attempt_that_never_reached_a_provider_costs_nothing()
    {
        // PC-278: a failure that reached no provider costs nothing. Checked before the estimate, because the estimate
        // is what an unmeasured call falls back to and a call that never happened is not an unmeasured one — charging
        // it the estimate was the gap the architecture review found.
        var shed = AiCallCharges.For(
            Options(), AiQuotaUnit.Credits, "test.anything", "fake-model", null, null, reachedProvider: false);

        Assert.Equal(0m, shed.Charged);
        Assert.False(shed.FromEstimate);
    }

    [Fact]
    public void An_attempt_that_reached_a_provider_and_failed_is_still_charged()
    {
        // The other side of the line, and the common case: a timeout waited for an answer, a rate limit and a safety
        // block came back, a malformed reply is a reply. The provider will bill for all of them.
        var answered = AiCallCharges.For(
            Options(), AiQuotaUnit.Credits, "test.anything", "fake-model", null, null, reachedProvider: true);

        Assert.Equal(10m, answered.Charged);
        Assert.True(answered.FromEstimate);
    }

    [Fact]
    public void A_fraction_of_a_credit_is_kept_rather_than_rounded_away()
    {
        var charge = AiCallCharges.For(Options(), AiQuotaUnit.Credits, "test.anything", "fake-model", 100, 0);

        // 100 input tokens at 300 credits per million. Rounding to whole credits would record every short call as
        // nothing.
        Assert.Equal(0.03m, charge.Charged);
    }
}

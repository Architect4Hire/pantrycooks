using System.Globalization;

namespace PantryCooks.Ai.Domain.Managers.Metering;

/// <summary>What an allowance and a period's totals are denominated in.</summary>
/// <remarks>
/// <para>
/// <b>The unit is frozen onto a period as well as onto the account's row</b>, which is why it is a column at all
/// rather than a constant. Changing an account's unit changes what <em>new</em> periods accumulate in; the running
/// period's totals were accumulated in the old unit and the two are not comparable, so a change takes effect at the
/// next roll instead of corrupting the current one.
/// </para>
/// <para>
/// The conversion from provider-reported tokens into whichever unit is in force is configuration applied by domain
/// code at settlement. A model never takes part in it and never sees a balance.
/// </para>
/// </remarks>
public enum AiQuotaUnit
{
    /// <summary>Not declared. Never valid on a stored row; the check constraint refuses it.</summary>
    Unspecified = 0,

    /// <summary>The unit PantryCooks meters in: a weighted, model-normalized measure of work.</summary>
    /// <remarks>
    /// <b>Raw tokens were refused as the default deliberately.</b> A token is not a unit of value: an output token
    /// costs several times an input token, and a token on one model costs an order of magnitude more than on another —
    /// which a cook can neither see nor choose. Metering in tokens would let a model swap silently re-price everyone's
    /// allowance.
    /// </remarks>
    Credits = 1,

    /// <summary>Raw provider-reported tokens, for a deployment that genuinely wants to meter the underlying resource.</summary>
    /// <remarks>
    /// Declared rather than used. It carries every caveat in <see cref="Credits"/>' remarks, and an account metered
    /// this way cannot be compared with one metered in credits — which is what the frozen per-period unit exists to
    /// keep straight.
    /// </remarks>
    Tokens = 2,
}

/// <summary>How long one allowance period runs.</summary>
public enum AiQuotaPeriodLength
{
    /// <summary>Not declared. Never valid on a stored row.</summary>
    Unspecified = 0,

    Daily = 1,

    Weekly = 2,

    Monthly = 3,
}

/// <summary>Where a hold stands.</summary>
public enum AiHoldStatus
{
    /// <summary>Not declared. Never valid on a stored row.</summary>
    Unspecified = 0,

    /// <summary>Taken at admission and not yet resolved: the run may call a provider.</summary>
    Held = 1,

    /// <summary>The run finished and the period was charged what it actually cost.</summary>
    Settled = 2,

    /// <summary>The run never called a provider, so the whole hold went back.</summary>
    Released = 3,

    /// <summary>
    /// The run's lease lapsed and the sweep released the hold. Its own status rather than
    /// <see cref="Released"/>, because an operator looking at a period full of these is looking at workers that are
    /// dying mid-flight, not at runs that were cancelled.
    /// </summary>
    Expired = 4,
}

/// <summary>Why a run was not admitted.</summary>
public enum AiAdmissionOutcome
{
    /// <summary>Not declared.</summary>
    Unspecified = 0,

    /// <summary>A hold was taken; the run may call a provider.</summary>
    Admitted = 1,

    /// <summary>The period's allowance would be exceeded by this run's hold.</summary>
    AllowanceSpent = 2,

    /// <summary>AI is switched off for this account, whatever allowance remains.</summary>
    Suspended = 3,

    /// <summary>
    /// Two runs reached for the same period at once and this one lost. Not a refusal of the request: the caller reads
    /// the period again and tries, up to <see cref="AiQuotaPolicy.ContendedWriteAttempts"/> times.
    /// </summary>
    Contended = 4,
}

/// <summary>
/// The invariants of admission and settlement that are the platform's decision rather than a deployment's.
/// </summary>
/// <remarks>
/// Deliberately small, and deliberately separate from <see cref="AiQuotaOptions"/>: what is here cannot be configured
/// wrong, and what is there has no single right answer for every deployment.
/// </remarks>
public static class AiQuotaPolicy
{
    /// <summary>How many times a contended write to a period is retried before the caller is told it is busy.</summary>
    /// <remarks>
    /// A period carries a row version because two runs reserving for one account must not both read the same remaining
    /// balance and both be admitted; the loser gets a conflict, and this is how many times it re-reads and tries
    /// again. Three, because the conflict window is one round trip and an account with enough concurrent runs to lose
    /// three in a row is better served by a requeue with backoff than by a fourth immediate attempt.
    /// </remarks>
    public const int ContendedWriteAttempts = 3;

    /// <summary>The most holds one sweep releases in a single pass.</summary>
    /// <remarks>
    /// Bounded so a backlog is worked through over several passes rather than in one transaction long enough to hold
    /// contended rows against live admissions.
    /// </remarks>
    public const int SweepBatchSize = 100;

    /// <summary>The highest day of the month a monthly period may be anchored to.</summary>
    /// <remarks>
    /// The 28th, so every month has the day. A period anchored to the 31st would roll on different dates in different
    /// months and skip February entirely, which is a calendar bug rather than a policy.
    /// </remarks>
    public const int MonthlyAnchorMax = 28;

    /// <summary>The longest a hold may stand before the sweep releases it.</summary>
    /// <remarks>
    /// The lease a run holds decides this in the ordinary case — the hold is released with the lease — and this is the
    /// ceiling for a hold whose lease is somehow longer. A run that has not finished within it has not finished.
    /// </remarks>
    public static readonly TimeSpan MaxHoldDuration = TimeSpan.FromMinutes(30);
}

/// <summary>Where one period's boundaries fall, worked out from an account's own calendar.</summary>
/// <remarks>
/// Pure arithmetic over an instant, a length, an anchor and a zone, so a period's edges are reproducible and testable
/// without a database. Every instant it returns is UTC; the zone decides which local day a boundary falls on, which is
/// the only reason a zone is involved at all.
/// </remarks>
public static class AiQuotaPeriodCalculator
{
    /// <summary>The period containing <paramref name="instant"/>.</summary>
    /// <param name="instant">A UTC instant, from <c>IClock</c>.</param>
    /// <param name="length">How long a period runs.</param>
    /// <param name="anchor">Which day it starts on, as <see cref="AiQuotaOptions.DefaultPeriodAnchor"/> describes.</param>
    /// <param name="timeZoneId">An IANA zone identifier.</param>
    public static (DateTimeOffset StartsAt, DateTimeOffset EndsAt) Period(
        DateTimeOffset instant, AiQuotaPeriodLength length, int anchor, string timeZoneId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(timeZoneId);

        var zone = Zone(timeZoneId);
        var local = TimeZoneInfo.ConvertTime(instant, zone);
        var day = DateOnly.FromDateTime(local.Date);

        var (startDay, endDay) = length switch
        {
            AiQuotaPeriodLength.Daily => (day, day.AddDays(1)),
            AiQuotaPeriodLength.Weekly => WeeklyBounds(day, anchor),
            AiQuotaPeriodLength.Monthly => MonthlyBounds(day, anchor),
            _ => throw new ArgumentOutOfRangeException(
                nameof(length), length, "A period has to have a declared length."),
        };

        return (StartOfDay(startDay, zone), StartOfDay(endDay, zone));
    }

    /// <summary>Whether <paramref name="timeZoneId"/> is a zone this machine can resolve.</summary>
    /// <remarks>
    /// Checked before a period is opened with it: a zone that cannot be resolved would make every later boundary
    /// calculation throw, long after the configuration that set it was written.
    /// </remarks>
    public static bool IsKnownTimeZone(string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            return false;
        }

        try
        {
            Zone(timeZoneId);
            return true;
        }
        catch (TimeZoneNotFoundException)
        {
            return false;
        }
        catch (InvalidTimeZoneException)
        {
            return false;
        }
    }

    /// <summary>How a period is named in a key and in a read: the local day it starts on.</summary>
    public static string Name(DateTimeOffset startsAt, string timeZoneId) =>
        TimeZoneInfo.ConvertTime(startsAt, Zone(timeZoneId)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static TimeZoneInfo Zone(string timeZoneId) => TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);

    private static (DateOnly Start, DateOnly End) WeeklyBounds(DateOnly day, int anchor)
    {
        var first = (DayOfWeek)Math.Clamp(anchor, 0, 6);
        var back = ((int)day.DayOfWeek - (int)first + 7) % 7;
        var start = day.AddDays(-back);
        return (start, start.AddDays(7));
    }

    private static (DateOnly Start, DateOnly End) MonthlyBounds(DateOnly day, int anchor)
    {
        var anchored = Math.Clamp(anchor, 1, AiQuotaPolicy.MonthlyAnchorMax);

        // Before the anchor day, this month's period began last month.
        var start = day.Day >= anchored
            ? new DateOnly(day.Year, day.Month, anchored)
            : new DateOnly(day.Year, day.Month, anchored).AddMonths(-1);

        return (start, start.AddMonths(1));
    }

    /// <summary>
    /// Midnight local, as a UTC instant.
    /// </summary>
    /// <remarks>
    /// A local midnight that does not exist — the hour a zone skips when summer time begins — is moved forward to the
    /// first instant that does, rather than throwing. A period boundary is a bookkeeping line, and refusing to open a
    /// period because a clock jumped would stop a cook using the product for an hour once a year.
    /// </remarks>
    private static DateTimeOffset StartOfDay(DateOnly day, TimeZoneInfo zone)
    {
        var midnight = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);

        while (zone.IsInvalidTime(midnight))
        {
            midnight = midnight.AddMinutes(1);
        }

        return new DateTimeOffset(midnight, zone.GetUtcOffset(midnight)).ToUniversalTime();
    }
}

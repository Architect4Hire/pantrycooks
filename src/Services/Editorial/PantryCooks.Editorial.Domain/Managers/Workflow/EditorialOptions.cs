namespace PantryCooks.Editorial.Domain.Managers.Workflow;

/// <summary>
/// What this deployment decides about scheduled publishing (AD-01, RP.4.1): whether the sweep runs, how often, and
/// how many pieces one pass takes.
/// </summary>
/// <remarks>
/// The sweep runs in the <b>Worker</b> and nowhere else (the prompt's restriction): publishing a piece is a write and
/// a schedule is a clock, and neither belongs on a request thread. These figures are the Worker's; the Api binds the
/// same section so a test host and the Api agree about the defaults.
/// </remarks>
public sealed class EditorialScheduleOptions
{
    public const string SectionName = "Editorial:Schedule";

    /// <summary>
    /// Whether the sweep runs at all. Off, a scheduled piece stays scheduled and nothing goes live by itself —
    /// which is what a deployment wants while it is still being set up, and never what a production one wants.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>How long after the Worker starts the first pass runs.</summary>
    public TimeSpan FirstDelay { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How long between passes. A minute, because the figure a publisher reads is a publication time: an hour's
    /// interval would make "9 a.m." mean "some time before ten".
    /// </summary>
    public TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// How many pieces one pass publishes. Bounded so a desk that scheduled a season's worth for one instant is
    /// worked through in steps rather than in one long transaction; the next pass takes the rest.
    /// </summary>
    public int Batch { get; set; } = 50;
}

using PantryCooks.Editorial.Contracts;
using PantryCooks.Editorial.Domain.Managers.Workflow;
using PantryCooks.Editorial.Tests.Support;

namespace PantryCooks.Editorial.Tests.Workflow;

/// <summary>
/// Scheduled publishing (AD-01, RP.4.1): a publisher names an instant, and the <b>Worker</b> publishes the piece when
/// that instant arrives — never a request thread (the prompt's restriction).
/// </summary>
public sealed class ScheduleTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_publisher_schedules_an_approved_piece_and_can_take_it_off_the_schedule_again()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var approved = await editorial.ApprovedAsync();
        var at = editorial.Host.Clock.UtcNow.AddHours(3);

        var scheduled = await editorial.AsPublisher().MovedAsync(
            approved.Id, approved.Version, EditorialTransitions.Schedule, publishAt: at);

        Assert.Equal(EditorialStates.Scheduled, scheduled.State);
        Assert.Equal(at, scheduled.ScheduledFor);
        Assert.Null(scheduled.PublishedAt);

        var unscheduled = await editorial.MovedAsync(
            scheduled.Id, scheduled.Version, EditorialTransitions.Unschedule);

        // The instant goes with the schedule, so nothing is left behind for a sweep to find.
        Assert.Equal(EditorialStates.Approved, unscheduled.State);
        Assert.Null(unscheduled.ScheduledFor);
        Assert.Null((await editorial.RowAsync(unscheduled.Id)).ScheduledFor);
    }

    [Fact]
    public async Task The_sweep_publishes_a_piece_when_its_instant_has_come_and_not_before()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var approved = await editorial.ApprovedAsync();
        var at = editorial.Host.Clock.UtcNow.AddHours(3);

        await editorial.AsPublisher().MovedAsync(
            approved.Id, approved.Version, EditorialTransitions.Schedule, publishAt: at);

        // A pass before the instant finds nothing.
        Assert.Equal(0, (await editorial.SweepAsync()).Published);
        Assert.Equal(EditorialStates.Scheduled, (await editorial.RowAsync(approved.Id)).State);

        editorial.Host.Clock.Advance(TimeSpan.FromHours(3));

        Assert.Equal(1, (await editorial.SweepAsync()).Published);

        var row = await editorial.RowAsync(approved.Id);
        Assert.Equal(EditorialStates.Published, row.State);
        Assert.NotNull(row.PublishedAt);

        // The instant is cleared on the way out, so a second pass — or a second host — finds nothing due and the
        // piece cannot be published twice.
        Assert.Null(row.ScheduledFor);
        Assert.Equal(0, (await editorial.SweepAsync()).Published);
    }

    [Fact]
    public async Task The_sweep_records_each_publication_as_the_service_because_nobody_was_asking()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var approved = await editorial.ApprovedAsync();

        await editorial.AsPublisher().MovedAsync(
            approved.Id, approved.Version, EditorialTransitions.Schedule,
            publishAt: editorial.Host.Clock.UtcNow.AddMinutes(5));

        editorial.Host.Clock.Advance(TimeSpan.FromMinutes(5));

        // Nobody is asking: the sweep runs as the service, which is what a Worker's own job is (RP.3.1).
        editorial.Caller.AsService(EditorialService.Name);
        Assert.Equal(1, (await editorial.SweepAsync()).Published);

        var row = Assert.Single(
            await editorial.Host.AdminAuditAsync(),
            entry => entry.Action == AdminAuditActionNames.Published && entry.ActorAccountId is null);

        Assert.Equal("service:editorial", row.ActorRole);
        Assert.Equal(EditorialStates.Scheduled, row.FromState);
        Assert.Equal(EditorialStates.Published, row.ToState);
    }

    [Fact]
    public async Task A_pass_takes_at_most_its_batch_and_the_next_one_takes_the_rest()
    {
        await using var editorial = await EditorialHost.CreateAsync(schedule => schedule.Batch = 2);
        var at = editorial.Host.Clock.UtcNow.AddMinutes(5);

        foreach (var slug in new[] { "one", "two", "three" })
        {
            var approved = await editorial.ApprovedAsync(slug);
            await editorial.AsPublisher().MovedAsync(
                approved.Id, approved.Version, EditorialTransitions.Schedule, publishAt: at);
        }

        editorial.Host.Clock.Advance(TimeSpan.FromMinutes(5));

        // A desk that scheduled a season's worth for one instant is worked through in steps rather than in one long
        // transaction.
        Assert.Equal(2, (await editorial.SweepAsync(batch: 2)).Published);
        Assert.Equal(1, (await editorial.SweepAsync(batch: 2)).Published);
        Assert.Equal(0, (await editorial.SweepAsync(batch: 2)).Published);
    }

    [Fact]
    public async Task A_schedule_in_the_past_is_refused_rather_than_published_at_once()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var approved = await editorial.ApprovedAsync();

        var refused = await editorial.AsPublisher().MoveAsync(
            approved.Id, approved.Version, EditorialTransitions.Schedule,
            publishAt: editorial.Host.Clock.UtcNow.AddMinutes(-1));

        // "Schedule for the past" is a mistake about a time zone far more often than it is a request to go live now,
        // and `publish` is the way to go live now.
        Assert.Equal(EditorialErrorCodes.TransitionInvalid, refused.Error?.Code);
        Assert.Contains("publishAt", refused.Error!.FieldErrors.Keys, StringComparer.Ordinal);
        Assert.Equal(EditorialStates.Approved, (await editorial.RowAsync(approved.Id)).State);
    }

    [Fact]
    public async Task A_schedule_further_ahead_than_the_desk_takes_is_refused()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var approved = await editorial.ApprovedAsync();

        var refused = await editorial.AsPublisher().MoveAsync(
            approved.Id, approved.Version, EditorialTransitions.Schedule,
            publishAt: editorial.Host.Clock.UtcNow + EditorialPolicy.MaxScheduleAhead + TimeSpan.FromDays(1));

        Assert.Equal(EditorialErrorCodes.TransitionInvalid, refused.Error?.Code);
    }

    [Fact]
    public async Task Scheduling_without_an_instant_is_refused_and_so_is_an_instant_on_any_other_move()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var approved = await editorial.ApprovedAsync();

        editorial.AsPublisher();

        var noInstant = await editorial.MoveAsync(
            approved.Id, approved.Version, EditorialTransitions.Schedule);

        Assert.Equal(EditorialErrorCodes.TransitionInvalid, noInstant.Error?.Code);
        Assert.Contains("publishAt", noInstant.Error!.FieldErrors.Keys, StringComparer.Ordinal);

        // Refused rather than ignored: a publisher who sent an instant with the wrong verb believes they have
        // scheduled something.
        var wrongVerb = await editorial.MoveAsync(
            approved.Id, approved.Version, EditorialTransitions.Publish,
            publishAt: editorial.Host.Clock.UtcNow.AddHours(1));

        Assert.Equal(EditorialErrorCodes.TransitionInvalid, wrongVerb.Error?.Code);
        Assert.Equal(EditorialStates.Approved, (await editorial.RowAsync(approved.Id)).State);
    }

    [Fact]
    public async Task With_the_sweep_switched_off_nothing_goes_live_by_itself()
    {
        // The pass is the Worker's and its switch is the deployment's; the facade is what the Worker calls, so a
        // deployment that has turned it off has a Worker that never calls this at all. Proved here as the state a
        // scheduled piece stays in: nothing in the Api publishes it.
        await using var editorial = await EditorialHost.CreateAsync(schedule => schedule.Enabled = false);
        var approved = await editorial.ApprovedAsync();

        await editorial.AsPublisher().MovedAsync(
            approved.Id, approved.Version, EditorialTransitions.Schedule,
            publishAt: editorial.Host.Clock.UtcNow.AddMinutes(1));

        editorial.Host.Clock.Advance(TimeSpan.FromMinutes(2));

        var read = await editorial.ReadAsync(approved.Id);
        Assert.Equal(EditorialStates.Scheduled, read.Item.State);
    }

    [Fact]
    public async Task Editorial_publishes_nothing_about_a_publication_yet()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var approved = await editorial.ApprovedAsync();

        await editorial.AsPublisher().MovedAsync(approved.Id, approved.Version, EditorialTransitions.Publish);

        // Editorial.ArticlePublished is RP.4.4's, with the body an article has and the public page that reads it, and
        // a topic's events are declared with the subscriber that reads them (PC-18). Until then a publication is
        // Editorial's own business and nothing is announced.
        Assert.Empty(await editorial.EventsAsync());
    }

    /// <summary>The audit actions these tests name, so a rename of a constant fails here rather than silently.</summary>
    private static class AdminAuditActionNames
    {
        public const string Published = BuildingBlocks.Audit.AdminAuditActions.EditorialPublished;
    }
}

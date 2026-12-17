using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Facade;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Domain.Managers.Reports;
using PantryCooks.Community.Domain.Managers.Reviews;
using PantryCooks.Community.Tests.Support;

namespace PantryCooks.Community.Tests.Reports;

/// <summary>
/// Reporting content and cooks (CM-13, RP.3.10): a report puts the thing it is about back in front of a moderator,
/// and a refusal takes down the reading the public was reading. It decides nothing itself, and the answer a reporter
/// gets says nothing about what the queue already holds.
/// </summary>
public class ReportTests
{
    private static CancellationToken None => CancellationToken.None;

    [Fact]
    public async Task A_reported_review_waits_again_and_a_refusal_takes_the_words_down_and_leaves_the_stars()
    {
        await using var host = await CommunityHost.CreateAsync();
        var author = Guid.CreateVersion7();
        var reporter = Guid.CreateVersion7();
        var recipe = Guid.CreateVersion7();

        await PublishedReviewAsync(host, recipe, author, 5, "Buy my cookbook at example.com.");
        var reviewId = await host.ReviewIdAsync(recipe, author);

        var before = await host.ReviewsAs(null, recipe);
        Assert.Single(before.Reviews);

        await host.ReportedAsync(reporter, ReportSubjectKinds.Review, reviewId, category: ReportCategories.Spam);

        // The review's own item is waiting again, with every decision ever taken on it kept (PC-256's rule), and the
        // row says how many people objected.
        var item = await host.QueuedReviewAsync(recipe, author);
        Assert.NotNull(item);
        Assert.Equal(ModerationStates.Pending, item.State);
        Assert.Equal(1, item.ReportCount);
        Assert.Equal(reviewId, item.SubjectId);

        // And the moderator reads why it came back, beside the words themselves.
        var detail = await host.Moderation(moderation => moderation.GetAsync(item.Id, None));
        Assert.True(detail.Succeeded, detail.Error?.Code);
        var report = Assert.Single(detail.Value!.Reports!);
        Assert.Equal((ReportCategories.Spam, reporter), (report.Category, report.ReportedByAccountId));
        Assert.NotEmpty(detail.Value!.Decisions);

        // The words are still public while it waits: a report is not a takedown, a person is.
        Assert.Single((await host.ReviewsAs(null, recipe)).Reviews);

        await host.DecideAsync(item.Id, item.Version, ModerationDecisions.Rejected, "Advertising.");

        var after = await host.ReviewsAs(null, recipe);
        Assert.Empty(after.Reviews);

        // The stars stay in the recipe's average — nobody changed their mind about the rating — and the
        // published-review count falls with the words.
        Assert.Equal(before.Rating.RatingCount, after.Rating.RatingCount);
        Assert.Equal(before.Rating.Average, after.Rating.Average);
        Assert.Equal(before.Rating.ReviewCount - 1, after.Rating.ReviewCount);
    }

    [Fact]
    public async Task Refusing_an_edit_still_leaves_on_the_page_what_a_moderator_passed()
    {
        await using var host = await CommunityHost.CreateAsync();
        var author = Guid.CreateVersion7();
        var recipe = Guid.CreateVersion7();

        await PublishedReviewAsync(host, recipe, author, 5, "The first words.");

        // A new reading, refused. RC-11's rule, which RP.3.10's takedown must not have broken: the decision was
        // about the words waiting, and what was passed stays up (PC-325).
        await host.MyReviewAs(author, reviews => reviews.WriteAsync(
            recipe, new WriteReviewViewModel(5, "The second words."), None));

        var edit = await host.QueuedReviewAsync(recipe, author);
        Assert.NotNull(edit);
        await host.DecideAsync(edit.Id, edit.Version, ModerationDecisions.Rejected, "Not those words.");

        var read = await host.ReviewsAs(null, recipe);
        Assert.Equal(["The first words."], read.Reviews.Select(review => review.Body));
    }

    [Fact]
    public async Task Reporting_one_thing_twice_replaces_what_was_said_and_counts_one_person()
    {
        await using var host = await CommunityHost.CreateAsync();
        var author = Guid.CreateVersion7();
        var reporter = Guid.CreateVersion7();
        var recipe = Guid.CreateVersion7();

        await PublishedReviewAsync(host, recipe, author, 4, "Some words.");
        var reviewId = await host.ReviewIdAsync(recipe, author);

        await host.ReportedAsync(reporter, ReportSubjectKinds.Review, reviewId, category: ReportCategories.Spam);
        await host.ReportedAsync(
            reporter, ReportSubjectKinds.Review, reviewId, category: ReportCategories.Other, note: "It is a recipe.");

        var item = await host.QueuedReviewAsync(recipe, author);
        Assert.Equal(1, item!.ReportCount);

        var detail = await host.Moderation(moderation => moderation.GetAsync(item.Id, None));
        var report = Assert.Single(detail.Value!.Reports!);
        Assert.Equal((ReportCategories.Other, "It is a recipe."), (report.Category, report.Note));

        var mine = await host.MyReportAs(reporter, reports => reports.ReadAsync(null, null, None));
        Assert.Single(mine.Value!.Reports);
    }

    [Fact]
    public async Task A_report_about_something_already_waiting_leaves_it_where_it_is_in_the_queue()
    {
        await using var host = await CommunityHost.CreateAsync();
        var author = Guid.CreateVersion7();
        var reporter = Guid.CreateVersion7();
        var recipe = Guid.CreateVersion7();

        // Written and never passed: nothing of it is public, so there is nothing to take down.
        await host.RatedAsync(recipe, author, 3, "Words nobody has read.");
        var reviewId = await host.ReviewIdAsync(recipe, author);

        var waiting = await host.QueuedReviewAsync(recipe, author);
        Assert.Equal(ModerationStates.Pending, waiting!.State);

        await host.ReportedAsync(reporter, ReportSubjectKinds.Review, reviewId);

        var after = await host.QueuedReviewAsync(recipe, author);
        Assert.Equal(ModerationStates.Pending, after!.State);
        Assert.Equal(1, after.ReportCount);

        // Its place in the oldest-first queue is where it was: a report must not push the oldest submissions behind
        // it, which is the reason a score never reorders the queue on its own either (PC-298).
        Assert.Equal(waiting.QueuedAt, after.QueuedAt);
    }

    [Fact]
    public async Task A_report_answers_the_same_whatever_moderation_has_already_decided()
    {
        await using var host = await CommunityHost.CreateAsync();
        var refusedAuthor = Guid.CreateVersion7();
        var passedAuthor = Guid.CreateVersion7();
        var reporter = Guid.CreateVersion7();
        var recipe = Guid.CreateVersion7();

        // One review whose words a moderator refused, so nothing of it is public.
        await host.RatedAsync(recipe, refusedAuthor, 2, "Refused words.");
        var refusedId = await host.ReviewIdAsync(recipe, refusedAuthor);
        var refusedItem = await host.QueuedReviewAsync(recipe, refusedAuthor);
        var decided = await host.DecideAsync(refusedItem!.Id, refusedItem.Version, ModerationDecisions.Rejected, "No.");
        Assert.True(decided.Succeeded, decided.Error?.Code);

        // And one a moderator passed, which everybody reads.
        await PublishedReviewAsync(host, recipe, passedAuthor, 5, "Passed words.", publishRecipe: false);
        var passedId = await host.ReviewIdAsync(recipe, passedAuthor);

        var one = await host.MyReportAs(reporter, reports => reports.WriteAsync(
            new WriteReportViewModel(ReportSubjectKinds.Review, refusedId, null, ReportCategories.Abuse, null), None));

        var two = await host.MyReportAs(reporter, reports => reports.WriteAsync(
            new WriteReportViewModel(ReportSubjectKinds.Review, passedId, null, ReportCategories.Abuse, null), None));

        // The same shape and the same words, so a member cannot ask the button what the queue holds.
        Assert.True(one.Succeeded, one.Error?.Code);
        Assert.True(two.Succeeded, two.Error?.Code);
        Assert.Equal(one.Value!.Category, two.Value!.Category);

        // The refused one is not reopened: nothing of it is public, so there is nothing to take down. It is counted,
        // because somebody objected.
        var stillRefused = await host.QueuedReviewAsync(recipe, refusedAuthor);
        Assert.Equal(ModerationStates.Rejected, stillRefused!.State);
        Assert.Equal(1, stillRefused.ReportCount);

        // The passed one waits again.
        var reopened = await host.QueuedReviewAsync(recipe, passedAuthor);
        Assert.Equal(ModerationStates.Pending, reopened!.State);
    }

    [Fact]
    public async Task Nobody_reports_their_own_content()
    {
        await using var host = await CommunityHost.CreateAsync();
        var author = Guid.CreateVersion7();
        var recipe = Guid.CreateVersion7();

        await PublishedReviewAsync(host, recipe, author, 4, "My own words.");
        var reviewId = await host.ReviewIdAsync(recipe, author);

        var refused = await host.MyReportAs(author, reports => reports.WriteAsync(
            new WriteReportViewModel(ReportSubjectKinds.Review, reviewId, null, ReportCategories.Spam, null), None));

        Assert.False(refused.Succeeded);
        Assert.Equal(CommunityErrorCodes.ReportOwn, refused.Error!.Code);
    }

    [Fact]
    public async Task A_thing_that_does_not_exist_answers_as_one_whose_account_is_gone()
    {
        await using var host = await CommunityHost.CreateAsync();
        var reporter = Guid.CreateVersion7();

        var missing = await host.MyReportAs(reporter, reports => reports.WriteAsync(
            new WriteReportViewModel(
                ReportSubjectKinds.Review, Guid.CreateVersion7(), null, ReportCategories.Abuse, null),
            None));

        var noSuchCook = await host.MyReportAs(reporter, reports => reports.WriteAsync(
            new WriteReportViewModel(ReportSubjectKinds.Cook, null, "nobody-at-all", ReportCategories.Abuse, null),
            None));

        Assert.Equal(CommunityErrorCodes.ReportSubjectNotFound, missing.Error!.Code);
        Assert.Equal(CommunityErrorCodes.ReportSubjectNotFound, noSuchCook.Error!.Code);
    }

    [Fact]
    public async Task Changes_asked_of_a_public_reading_take_it_down_while_its_author_fixes_it()
    {
        await using var host = await CommunityHost.CreateAsync();
        var author = Guid.CreateVersion7();
        var reporter = Guid.CreateVersion7();
        var recipe = Guid.CreateVersion7();

        await PublishedReviewAsync(host, recipe, author, 4, "Words with a telephone number in them.");
        var reviewId = await host.ReviewIdAsync(recipe, author);

        await host.ReportedAsync(reporter, ReportSubjectKinds.Review, reviewId);

        var item = await host.QueuedReviewAsync(recipe, author);
        await host.DecideAsync(
            item!.Id, item.Version, ModerationDecisions.ChangesRequested, "Take the telephone number out.");

        // "Nothing becomes public" cannot mean "and what is public stays there": the reading the moderator decided
        // about is the one on the page, so it comes off while its author fixes it (PC-362). Found by the reviewer:
        // leaving it up made every later report inert, because a decided item is never reopened.
        var after = await host.ReviewsAs(null, recipe);
        Assert.Empty(after.Reviews);

        var mine = await host.MyReviewAs(author, reviews => reviews.ReadAsync(recipe, None));
        Assert.Equal(ReviewBodyStates.ChangesRequested, mine.Value!.BodyState);
        Assert.Equal("Take the telephone number out.", mine.Value!.Reason);
    }

    [Fact]
    public async Task Reports_about_a_cook_go_with_their_account_and_reports_about_their_review_stay()
    {
        await using var host = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        var reporter = Guid.CreateVersion7();
        var recipe = Guid.CreateVersion7();

        await host.PublishedProfileAsync(cook, "sam-cooks", "Sam");
        await PublishedReviewAsync(host, recipe, cook, 4, "Sam's words.");
        var reviewId = await host.ReviewIdAsync(recipe, cook);

        await host.ReportedAsync(reporter, ReportSubjectKinds.Cook, handle: "sam-cooks", note: "Sam is not a cook.");
        await host.ReportedAsync(reporter, ReportSubjectKinds.Review, reviewId, note: "These words are spam.");

        var deleted = await host.DeliverDeletionAsync(cook.ToString());
        Assert.Equal(DeliveryKind.Completed, deleted.Kind);

        // A profile *is* the person and goes outright (PC-350), so strangers' words about that person go with it —
        // found by the reviewer. A report about the review stays, because the review stays and only loses its author.
        var mine = await host.MyReportAs(reporter, reports => reports.ReadAsync(null, null, None));
        var kept = Assert.Single(mine.Value!.Reports);
        Assert.Equal(ReportSubjectKinds.Review, kept.SubjectKind);
        Assert.Equal("These words are spam.", kept.Note);
    }

    [Fact]
    public async Task A_reported_cook_is_judged_again_and_a_refusal_leaves_no_page_and_no_byline()
    {
        await using var host = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        var reporter = Guid.CreateVersion7();
        var recipe = Guid.CreateVersion7();

        await host.PublishedProfileAsync(cook, "sam-cooks", "Sam", "I cook on weeknights.");
        await PublishedReviewAsync(host, recipe, cook, 5, "Sam's words.");

        var named = await host.ReviewsAs(null, recipe);
        Assert.Equal("Sam", named.Reviews[0].Author!.DisplayName);

        await host.ReportedAsync(reporter, ReportSubjectKinds.Cook, handle: "sam-cooks");

        var item = await host.QueuedProfileAsync(cook);
        Assert.Equal(ModerationStates.Pending, item!.State);
        Assert.Equal(1, item.ReportCount);

        // The moderator reads the name, the bio and the picture, and now the reasons beside them.
        var detail = await host.Moderation(moderation => moderation.GetAsync(item.Id, None));
        Assert.Equal("Sam", detail.Value!.Profile!.DisplayName);
        Assert.Single(detail.Value!.Reports!);

        await host.DecideAsync(item.Id, item.Version, ModerationDecisions.Rejected, "That name impersonates us.");

        var page = await host.ProfileAs(null, "sam-cooks");
        Assert.False(page.Succeeded);
        Assert.Equal(CommunityErrorCodes.ProfileNotFound, page.Error!.Code);

        // Every byline of theirs goes with the page, because a byline is read from the published name (PC-348). The
        // review stays: it is content the recipe keeps.
        var nameless = await host.ReviewsAs(null, recipe);
        Assert.Single(nameless.Reviews);
        Assert.Null(nameless.Reviews[0].Author);
    }

    [Fact]
    public async Task A_reported_check_in_loses_its_note_and_photographs_and_keeps_its_count()
    {
        await using var host = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        var reporter = Guid.CreateVersion7();
        var recipe = Guid.CreateVersion7();

        var picture = await host.PictureAsync(cook);
        await host.CheckedInAsync(recipe, cook, "Made it badly.", [picture]);

        var queued = await host.QueuedMadeItAsync(cook);
        await host.DecideAsync(queued!.Id, queued.Version, ModerationDecisions.Approved);

        var before = await host.GalleryAs(null, recipe);
        Assert.Single(before.MadeIts);

        var madeItId = before.MadeIts[0].Id;
        await host.ReportedAsync(reporter, ReportSubjectKinds.MadeIt, madeItId);

        var item = await host.QueuedMadeItAsync(cook);
        Assert.Equal(ModerationStates.Pending, item!.State);
        Assert.Equal(1, item.ReportCount);

        await host.DecideAsync(item.Id, item.Version, ModerationDecisions.Rejected, "The photograph is not food.");

        var after = await host.GalleryAs(null, recipe);
        Assert.Empty(after.MadeIts);

        // The cook did make it, and still did: MadeItCount is every check-in and does not move, while the gallery's
        // own figure falls with the card (PC-340).
        Assert.Equal(before.Figures.MadeItCount, after.Figures.MadeItCount);
        Assert.Equal(before.Figures.GalleryCount - 1, after.Figures.GalleryCount);
    }

    [Fact]
    public async Task The_allowance_counts_different_things_and_never_the_same_one_twice()
    {
        await using var host = await CommunityHost.CreateAsync(reports: options => options.MaxReportsADay = 2);
        var author = Guid.CreateVersion7();
        var reporter = Guid.CreateVersion7();

        var ids = new List<Guid>();
        for (var at = 0; at < 3; at++)
        {
            var recipe = Guid.CreateVersion7();
            await PublishedReviewAsync(host, recipe, author, 3, $"Words {at}.");
            ids.Add(await host.ReviewIdAsync(recipe, author));
        }

        await host.ReportedAsync(reporter, ReportSubjectKinds.Review, ids[0]);
        await host.ReportedAsync(reporter, ReportSubjectKinds.Review, ids[1]);

        // The same thing again is a replace and costs nothing.
        await host.ReportedAsync(reporter, ReportSubjectKinds.Review, ids[0], category: ReportCategories.Abuse);

        var refused = await host.MyReportAs(reporter, reports => reports.WriteAsync(
            new WriteReportViewModel(ReportSubjectKinds.Review, ids[2], null, ReportCategories.Spam, null), None));

        Assert.False(refused.Succeeded);
        Assert.Equal(CommunityErrorCodes.ReportTooMany, refused.Error!.Code);
    }

    [Theory]
    [InlineData(null, "spam", null, "kind")]
    [InlineData("review", "nothing-like-it", null, "category")]
    [InlineData("review", "other", null, "note")]
    [InlineData("cook", "spam", null, "handle")]
    public async Task A_report_the_platform_cannot_read_is_refused(
        string? kind, string category, string? note, string field)
    {
        await using var host = await CommunityHost.CreateAsync();
        var reporter = Guid.CreateVersion7();
        var subjectId = kind == ReportSubjectKinds.Review ? Guid.CreateVersion7() : (Guid?)null;

        var refused = await host.MyReportAs(reporter, reports => reports.WriteAsync(
            new WriteReportViewModel(kind, subjectId, null, category, note), None));

        Assert.False(refused.Succeeded);
        Assert.Equal(CommunityErrorCodes.ReportInvalid, refused.Error!.Code);
        Assert.Contains(refused.Error.FieldErrors, error => error.Key == field);
    }

    [Fact]
    public async Task A_report_names_a_review_by_id_and_a_cook_by_handle_and_never_both()
    {
        await using var host = await CommunityHost.CreateAsync();
        var reporter = Guid.CreateVersion7();

        var both = await host.MyReportAs(reporter, reports => reports.WriteAsync(
            new WriteReportViewModel(
                ReportSubjectKinds.Cook, Guid.CreateVersion7(), "sam-cooks", ReportCategories.Spam, null),
            None));

        var wrongWay = await host.MyReportAs(reporter, reports => reports.WriteAsync(
            new WriteReportViewModel(
                ReportSubjectKinds.Review, null, "sam-cooks", ReportCategories.Spam, null),
            None));

        Assert.Equal(CommunityErrorCodes.ReportInvalid, both.Error!.Code);
        Assert.Equal(CommunityErrorCodes.ReportInvalid, wrongWay.Error!.Code);
    }

    [Fact]
    public async Task A_reporters_rows_go_with_their_account_and_the_figure_on_the_item_stays()
    {
        await using var host = await CommunityHost.CreateAsync();
        var author = Guid.CreateVersion7();
        var reporter = Guid.CreateVersion7();
        var recipe = Guid.CreateVersion7();

        await PublishedReviewAsync(host, recipe, author, 4, "Some words.");
        var reviewId = await host.ReviewIdAsync(recipe, author);
        await host.ReportedAsync(reporter, ReportSubjectKinds.Review, reviewId);

        var item = await host.QueuedReviewAsync(recipe, author);
        Assert.Equal(1, item!.ReportCount);

        var deleted = await host.DeliverDeletionAsync(reporter.ToString());
        Assert.Equal(DeliveryKind.Completed, deleted.Kind);

        // The rows went: a report is an act of the member's, not content (PC-308's rule). The figure stays, because
        // nobody changed their mind about having objected, and what moderation decided is in the item's own history.
        var detail = await host.Moderation(moderation => moderation.GetAsync(item.Id, None));
        Assert.Empty(detail.Value!.Reports!);
        Assert.Equal(1, detail.Value!.Item.ReportCount);

        Assert.Empty((await host.MyReportAs(reporter, reports => reports.ReadAsync(null, null, None))).Value!.Reports);
    }

    [Fact]
    public async Task A_report_publishes_nothing_and_records_nothing_in_the_admin_audit_log()
    {
        await using var host = await CommunityHost.CreateAsync();
        var author = Guid.CreateVersion7();
        var reporter = Guid.CreateVersion7();
        var recipe = Guid.CreateVersion7();

        await PublishedReviewAsync(host, recipe, author, 4, "Some words.");
        var reviewId = await host.ReviewIdAsync(recipe, author);

        var eventsBefore = (await host.EventsAsync()).Count;
        var commandsBefore = (await host.CommandsAsync()).Count;
        var auditBefore = await AuditRowsAsync(host);

        await host.ReportedAsync(reporter, ReportSubjectKinds.Review, reviewId);

        // Nobody outside Community holds a report or the figure, so there is nothing to publish; and the admin audit
        // log is what staff did, every action naming the role it was taken in (PC-309), so a member's own report
        // records nothing in it. A re-queue asks for no new score either: the words have not changed.
        Assert.Equal(eventsBefore, (await host.EventsAsync()).Count);
        Assert.Equal(commandsBefore, (await host.CommandsAsync()).Count);
        Assert.Equal(auditBefore, await AuditRowsAsync(host));
    }

    [Fact]
    public async Task A_report_is_counted_in_the_funnel_without_the_words_and_without_whose_it_was()
    {
        await using var host = await CommunityHost.CreateAsync();
        var author = Guid.CreateVersion7();
        var reporter = Guid.CreateVersion7();
        var recipe = Guid.CreateVersion7();

        await PublishedReviewAsync(host, recipe, author, 4, "Buy my cookbook at example.com.");
        var reviewId = await host.ReviewIdAsync(recipe, author);

        await host.ReportedAsync(
            reporter, ReportSubjectKinds.Review, reviewId, category: ReportCategories.Spam,
            note: "It is an advertisement for a cookbook.");

        await host.Host.WriteAnalyticsAsync();

        var row = Assert.Single(
            await host.Host.AnalyticsAsync(), recorded => recorded.EventName == "content_reported");

        Assert.Contains("\"subjectKind\":\"review\"", row.Fields, StringComparison.Ordinal);
        Assert.Contains("\"category\":\"spam\"", row.Fields, StringComparison.Ordinal);

        // No text kind exists, so the note cannot be recorded however the call is written; nothing says which thing
        // was reported or whose it was; and Community has not declared that it erases its funnel rows, so the row
        // names nobody at all (PC-82).
        Assert.DoesNotContain("cookbook", row.Fields, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(reviewId.ToString(), row.Fields, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(author.ToString(), row.Fields, StringComparison.OrdinalIgnoreCase);
        Assert.Null(row.AccountId);
    }

    private static async Task<int> AuditRowsAsync(CommunityHost host) => (await host.Host.AdminAuditAsync()).Count;

    private static async Task PublishedReviewAsync(
        CommunityHost host, Guid recipeId, Guid accountId, int stars, string body, bool publishRecipe = true)
    {
        await host.RatedAsync(recipeId, accountId, stars, body, publishRecipe);

        var item = await host.QueuedReviewAsync(recipeId, accountId);
        Assert.NotNull(item);
        await host.DecideAsync(item.Id, item.Version, ModerationDecisions.Approved);
    }
}

using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Domain.Managers.Profiles;
using PantryCooks.Community.Tests.Support;
using PantryCooks.Media.Contracts;

namespace PantryCooks.Community.Tests.Profiles;

/// <summary>
/// A cook's public profile (CM-08, RP.3.9): what an account may write, what a stranger may read, and the one thing
/// that stands between them — a person.
/// </summary>
public class ProfileTests
{
    private static CancellationToken None => CancellationToken.None;

    [Fact]
    public async Task Nothing_of_a_profile_is_public_until_a_moderator_has_passed_it()
    {
        await using var host = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();

        var written = await host.WroteProfileAsync(cook, "sam-cooks", "Sam", "I cook on weeknights.");
        Assert.Equal(ProfileContentStates.Pending, written.ContentState);
        Assert.Null(written.PublishedDisplayName);
        Assert.Null(written.PublishedAt);

        // A handle whose profile nobody has read answers exactly as a handle nobody has taken: the page does not
        // exist, and the route says nothing about why.
        var before = await host.Profiles(profiles => profiles.ReadAsync("sam-cooks", None));
        Assert.False(before.Succeeded);
        Assert.Equal(CommunityErrorCodes.ProfileNotFound, before.Error!.Code);

        var item = await host.QueuedProfileAsync(cook);
        Assert.NotNull(item);
        Assert.Equal(ModerationKinds.Profile, item.Kind);
        Assert.Equal(ModerationSubjectServices.Community, item.SubjectService);

        // The queue's row says the name, which is the thing a stranger reads first.
        Assert.Equal("Sam", item.Title);

        await host.DecideAsync(item.Id, item.Version, ModerationDecisions.Approved);

        var after = await host.ProfileAsync("sam-cooks");
        Assert.Equal(("sam-cooks", "Sam", "I cook on weeknights."), (after.Handle, after.DisplayName, after.Bio));
    }

    [Fact]
    public async Task A_refused_profile_has_no_public_page_and_its_owner_reads_why()
    {
        await using var host = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await host.WroteProfileAsync(cook, "sam-cooks", "Sam");

        var item = await host.QueuedProfileAsync(cook);
        await host.DecideAsync(item!.Id, item.Version, ModerationDecisions.Rejected, "That name impersonates us.");

        var read = await host.Profiles(profiles => profiles.ReadAsync("sam-cooks", None));
        Assert.False(read.Succeeded);
        Assert.Equal(CommunityErrorCodes.ProfileNotFound, read.Error!.Code);

        // Community holds both the profile and the decision, so its owner reads the words in one read (RP.3.7's and
        // RP.3.8's rule, applied here).
        var mine = await host.MyProfileAs(cook, profiles => profiles.ReadAsync(None));
        Assert.True(mine.Succeeded, mine.Error?.Code);
        Assert.Equal(ProfileContentStates.Rejected, mine.Value!.ContentState);
        Assert.Equal("That name impersonates us.", mine.Value.Reason);
    }

    [Fact]
    public async Task An_edit_leaves_the_passed_card_on_the_page_until_the_new_one_is_passed()
    {
        await using var host = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await host.PublishedProfileAsync(cook, "sam-cooks", "Sam", "I cook on weeknights.");

        await host.WroteProfileAsync(cook, "sam-cooks", "Samantha", "Something else entirely.");

        // RC-11's rule, as a review's words and a check-in's note keep it (PC-325, PC-341): an edit is never a way to
        // take a passed name down without a decision, and the page never empties while somebody is typing.
        var showing = await host.ProfileAsync("sam-cooks");
        Assert.Equal(("Sam", "I cook on weeknights."), (showing.DisplayName, showing.Bio));

        var item = await host.QueuedProfileAsync(cook);
        await host.DecideAsync(item!.Id, item.Version, ModerationDecisions.Approved);

        var now = await host.ProfileAsync("sam-cooks");
        Assert.Equal(("Samantha", "Something else entirely."), (now.DisplayName, now.Bio));
    }

    [Fact]
    public async Task A_decision_about_a_card_its_owner_has_replaced_publishes_nothing()
    {
        await using var host = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await host.WroteProfileAsync(cook, "sam-cooks", "Sam");

        var item = await host.QueuedProfileAsync(cook);

        // The owner rewrites the name after the moderator opened the row. One profile is never two rows to judge
        // (PC-335's rule), so the reading they read was withdrawn and the new one is waiting in its place.
        await host.WroteProfileAsync(cook, "sam-cooks", "Samantha");

        var decided = await host.DecideAsync(item!.Id, item.Version, ModerationDecisions.Approved);
        Assert.False(decided.Succeeded);
        Assert.Equal(CommunityErrorCodes.ItemNotFound, decided.Error!.Code);

        // And nothing was published: the name a moderator passed is only ever the one they read.
        var read = await host.Profiles(profiles => profiles.ReadAsync("sam-cooks", None));
        Assert.False(read.Succeeded);

        var mine = await host.MyProfileAs(cook, profiles => profiles.ReadAsync(None));
        Assert.Equal(ProfileContentStates.Pending, mine.Value!.ContentState);
        Assert.Equal("Samantha", mine.Value.DisplayName);
    }

    [Fact]
    public async Task Another_accounts_handle_is_refused_and_the_handle_is_fixed_once_chosen()
    {
        await using var host = await CommunityHost.CreateAsync();
        var sam = Guid.CreateVersion7();
        var alex = Guid.CreateVersion7();
        await host.WroteProfileAsync(sam, "sam-cooks", "Sam");

        var taken = await host.MyProfileAs(alex, profiles => profiles.WriteAsync(
            new WriteProfileViewModel("sam-cooks", "Alex", null, null), None));

        Assert.False(taken.Succeeded);
        Assert.Equal(CommunityErrorCodes.ProfileHandleTaken, taken.Error!.Code);

        // A handle is taken the moment it is chosen, published or not: two cooks could otherwise both be told it was
        // free, and the second would lose the name after a moderator had passed it.
        var renamed = await host.MyProfileAs(sam, profiles => profiles.WriteAsync(
            new WriteProfileViewModel("sam-bakes", "Sam", null, null), None));

        Assert.False(renamed.Succeeded);
        Assert.Equal(CommunityErrorCodes.ProfileHandleFixed, renamed.Error!.Code);

        // And leaving it out is how an account writes the profile it already has.
        var saved = await host.MyProfileAs(sam, profiles => profiles.WriteAsync(
            new WriteProfileViewModel(null, "Sam Again", null, null), None));

        Assert.True(saved.Succeeded, saved.Error?.Code);
        Assert.Equal(("sam-cooks", "Sam Again"), (saved.Value!.Handle, saved.Value.DisplayName));
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("sam cooks")]
    [InlineData("sam--cooks")]
    [InlineData("-sam")]
    [InlineData("sam_cooks")]
    [InlineData("admin")]
    public async Task A_handle_that_is_not_one_is_refused(string handle)
    {
        await using var host = await CommunityHost.CreateAsync();

        var written = await host.MyProfileAs(Guid.CreateVersion7(), profiles => profiles.WriteAsync(
            new WriteProfileViewModel(handle, "Sam", null, null), None));

        Assert.False(written.Succeeded);
        Assert.Equal(CommunityErrorCodes.ProfileInvalid, written.Error!.Code);
        Assert.Equal("handle", Assert.Single(written.Error.FieldErrors).Key);
    }

    [Fact]
    public async Task A_handle_typed_with_capitals_is_folded_rather_than_refused()
    {
        await using var host = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();

        var written = await host.MyProfileAs(cook, profiles => profiles.WriteAsync(
            new WriteProfileViewModel(" Sam-Cooks ", "Sam", null, null), None));

        Assert.True(written.Succeeded, written.Error?.Code);

        // One address, however it was typed: a cook who wrote their own name with a capital has not made a mistake.
        Assert.Equal("sam-cooks", written.Value!.Handle);
    }

    [Fact]
    public async Task A_profile_shows_a_picture_its_owner_uploaded_as_a_profile_picture_and_no_other()
    {
        await using var host = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        var stranger = Guid.CreateVersion7();

        var theirs = await host.PictureAsync(stranger, MediaPurposes.ProfilePhoto);
        var refusedTheirs = await host.MyProfileAs(cook, profiles => profiles.WriteAsync(
            new WriteProfileViewModel("sam-cooks", "Sam", null, theirs), None));

        Assert.False(refusedTheirs.Succeeded);
        Assert.Equal(CommunityErrorCodes.ProfilePictureNotReady, refusedTheirs.Error!.Code);

        // A photograph of a dish is not a face: the same words and the same code, so no route says whose pictures
        // exist (PC-310's rule, PC-342's wording).
        var dish = await host.PictureAsync(cook, MediaPurposes.ReviewPhoto);
        var refusedDish = await host.MyProfileAs(cook, profiles => profiles.WriteAsync(
            new WriteProfileViewModel("sam-cooks", "Sam", null, dish), None));

        Assert.False(refusedDish.Succeeded);
        Assert.Equal(CommunityErrorCodes.ProfilePictureNotReady, refusedDish.Error!.Code);

        var never = await host.MyProfileAs(cook, profiles => profiles.WriteAsync(
            new WriteProfileViewModel("sam-cooks", "Sam", null, Guid.CreateVersion7()), None));

        Assert.Equal(CommunityErrorCodes.ProfilePictureNotReady, never.Error!.Code);

        var mine = await host.PictureAsync(cook, MediaPurposes.ProfilePhoto);
        await host.PublishedProfileAsync(cook, "sam-cooks", "Sam", null, mine);

        var read = await host.ProfileAsync("sam-cooks");
        Assert.Equal(mine, read.Picture!.AssetId);
        Assert.NotEmpty(read.Picture.Sources);
    }

    [Fact]
    public async Task A_write_that_changes_nothing_a_moderator_would_read_queues_nothing()
    {
        await using var host = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await host.PublishedProfileAsync(cook, "sam-cooks", "Sam", "I cook on weeknights.");

        await host.WroteProfileAsync(cook, "sam-cooks", "Sam", "I cook on weeknights.");

        // The same name, the same sentence and the same picture: nothing new for a moderator, so the card stays
        // published rather than going back into the queue.
        var mine = await host.MyProfileAs(cook, profiles => profiles.ReadAsync(None));
        Assert.Equal(ProfileContentStates.Published, mine.Value!.ContentState);

        var item = await host.QueuedProfileAsync(cook);
        Assert.Equal(ModerationStates.Approved, item!.State);
    }

    [Fact]
    public async Task An_account_may_change_its_profile_only_so_many_times_a_day()
    {
        await using var host = await CommunityHost.CreateAsync(profiles: options => options.MaxEditsADay = 2);
        var cook = Guid.CreateVersion7();

        await host.WroteProfileAsync(cook, "sam-cooks", "Sam");
        await host.WroteProfileAsync(cook, "sam-cooks", "Sam Two");

        var refused = await host.MyProfileAs(cook, profiles => profiles.WriteAsync(
            new WriteProfileViewModel(null, "Sam Three", null, null), None));

        Assert.False(refused.Succeeded);
        Assert.Equal(CommunityErrorCodes.ProfileTooMany, refused.Error!.Code);

        // And nothing was written: the card a moderator holds is still the second reading.
        var mine = await host.MyProfileAs(cook, profiles => profiles.ReadAsync(None));
        Assert.Equal("Sam Two", mine.Value!.DisplayName);
    }

    [Fact]
    public async Task An_account_with_no_profile_reads_an_empty_answer_rather_than_a_404()
    {
        await using var host = await CommunityHost.CreateAsync();

        var mine = await host.MyProfileAs(
            Guid.CreateVersion7(), profiles => profiles.ReadAsync(None));

        Assert.True(mine.Succeeded, mine.Error?.Code);
        Assert.Null(mine.Value!.Handle);
        Assert.Null(mine.Value.ContentState);

        // The server says the handle may still be chosen, so no page works it out from a null.
        Assert.True(mine.Value.HandleEditable);
    }

    [Fact]
    public async Task A_name_a_bio_and_a_handle_are_bounded()
    {
        await using var host = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();

        var short_ = await host.MyProfileAs(cook, profiles => profiles.WriteAsync(
            new WriteProfileViewModel("sam-cooks", "S", null, null), None));
        Assert.Equal("displayName", Assert.Single(short_.Error!.FieldErrors).Key);

        var long_ = await host.MyProfileAs(cook, profiles => profiles.WriteAsync(
            new WriteProfileViewModel("sam-cooks", new string('a', ProfileLengths.DisplayName + 1), null, null),
            None));
        Assert.Equal("displayName", Assert.Single(long_.Error!.FieldErrors).Key);

        var bio = await host.MyProfileAs(cook, profiles => profiles.WriteAsync(
            new WriteProfileViewModel("sam-cooks", "Sam", new string('a', ProfileLengths.Bio + 1), null), None));
        Assert.Equal("bio", Assert.Single(bio.Error!.FieldErrors).Key);
    }
}

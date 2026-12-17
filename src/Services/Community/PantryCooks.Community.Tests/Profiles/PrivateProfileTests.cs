using Microsoft.Extensions.DependencyInjection;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Facade;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Domain.Managers.Profiles;
using PantryCooks.Community.Tests.Support;

namespace PantryCooks.Community.Tests.Profiles;

/// <summary>
/// A private profile (CM-13, RP.3.10): there is no page, and what a private cook still shows is their display name
/// beside the content they made public — without a link, because there is nothing to visit (PC-355).
/// </summary>
public class PrivateProfileTests
{
    private static CancellationToken None => CancellationToken.None;

    [Fact]
    public async Task A_private_profile_has_no_page_and_no_section_either()
    {
        await using var host = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        var stranger = Guid.CreateVersion7();

        await host.PublishedProfileAsync(cook, "sam-cooks", "Sam", "I cook on weeknights.");
        Assert.True((await host.ProfileAs(null, "sam-cooks")).Succeeded);

        var hidden = await host.WroteProfileAsync(
            cook, "sam-cooks", "Sam", "I cook on weeknights.", visibility: ProfileVisibilities.Private);

        Assert.Equal(ProfileVisibilities.Private, hidden.Visibility);

        // Nobody reads it: a stranger, an anonymous visitor — which is every server-rendered page — and its own
        // owner, who reads theirs at /api/v1/me/profile. The same 404 as a handle nobody has taken
        // (.claude/rules/tenancy.md, "Resolution"; .claude/rules/auth.md).
        foreach (var reader in new Guid?[] { null, stranger, cook })
        {
            var read = await host.ProfileAs(reader, "sam-cooks");
            Assert.False(read.Succeeded);
            Assert.Equal(CommunityErrorCodes.ProfileNotFound, read.Error!.Code);
        }

        var sections = await host.ReadingAs(stranger, provider => provider
            .GetRequiredService<IPublicProfileFacade>()
            .ReadRecipesAsync("sam-cooks", null, null, None));

        Assert.False(sections.Succeeded);
        Assert.Equal(CommunityErrorCodes.ProfileNotFound, sections.Error!.Code);
    }

    [Fact]
    public async Task A_private_cooks_name_is_still_on_their_review_and_carries_no_link()
    {
        await using var host = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        var recipe = Guid.CreateVersion7();

        await host.PublishedProfileAsync(cook, "sam-cooks", "Sam");
        await host.RatedAsync(recipe, cook, 5, "Sam's words.");
        var item = await host.QueuedReviewAsync(recipe, cook);
        await host.DecideAsync(item!.Id, item.Version, ModerationDecisions.Approved);

        var public_ = await host.ReviewsAs(null, recipe);
        Assert.True(public_.Reviews[0].Author!.Linked);

        await host.WroteProfileAsync(cook, "sam-cooks", "Sam", visibility: ProfileVisibilities.Private);

        var after = await host.ReviewsAs(null, recipe);
        var byline = after.Reviews[0].Author;

        // The one thing a private profile shows. The name stays; the link does not, because the page it would go to
        // is a 404 — and the server says which it is, rather than a page working it out.
        Assert.NotNull(byline);
        Assert.Equal("Sam", byline.DisplayName);
        Assert.False(byline.Linked);
    }

    [Fact]
    public async Task Turning_a_profile_private_asks_nobody_and_spends_nothing()
    {
        await using var host = await CommunityHost.CreateAsync(profiles: options => options.MaxEditsADay = 1);
        var cook = Guid.CreateVersion7();

        await host.PublishedProfileAsync(cook, "sam-cooks", "Sam");

        var passed = await host.QueuedProfileAsync(cook);
        Assert.Equal(ModerationStates.Approved, passed!.State);

        // The allowance is one reading a day and it has been spent. Turning the page off is not a reading: a
        // moderator judged the name, the sentence and the face, and none of them changed.
        var hidden = await host.WroteProfileAsync(
            cook, "sam-cooks", "Sam", visibility: ProfileVisibilities.Private);

        Assert.Equal(ProfileVisibilities.Private, hidden.Visibility);
        Assert.Equal(ProfileContentStates.Published, hidden.ContentState);

        var after = await host.QueuedProfileAsync(cook);
        Assert.Equal(ModerationStates.Approved, after!.State);
        Assert.Equal(passed.Version, after.Version);
    }

    [Fact]
    public async Task Turning_it_public_again_shows_the_reading_a_moderator_already_passed()
    {
        await using var host = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();

        await host.PublishedProfileAsync(cook, "sam-cooks", "Sam", "I cook on weeknights.");
        await host.WroteProfileAsync(
            cook, "sam-cooks", "Sam", "I cook on weeknights.", visibility: ProfileVisibilities.Private);

        await host.WroteProfileAsync(
            cook, "sam-cooks", "Sam", "I cook on weeknights.", visibility: ProfileVisibilities.Public);

        var read = await host.ProfileAsync("sam-cooks");
        Assert.Equal(("Sam", "I cook on weeknights."), (read.DisplayName, read.Bio));
    }

    [Fact]
    public async Task A_write_that_leaves_visibility_out_keeps_what_the_profile_has()
    {
        await using var host = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();

        await host.PublishedProfileAsync(cook, "sam-cooks", "Sam");
        await host.WroteProfileAsync(cook, "sam-cooks", "Sam", visibility: ProfileVisibilities.Private);

        // The one thing this replace does not replace: what an omission would destroy is a deliberate choice to be
        // private, and the server cannot put that back.
        var written = await host.WroteProfileAsync(cook, "sam-cooks", "Samantha");

        Assert.Equal(ProfileVisibilities.Private, written.Visibility);
    }

    [Fact]
    public async Task A_new_profile_is_public_unless_its_first_write_says_otherwise()
    {
        await using var host = await CommunityHost.CreateAsync();
        var open = Guid.CreateVersion7();
        var closed = Guid.CreateVersion7();

        var first = await host.WroteProfileAsync(open, "sam-cooks", "Sam");
        var second = await host.WroteProfileAsync(
            closed, "alex-bakes", "Alex", visibility: ProfileVisibilities.Private);

        Assert.Equal(ProfileVisibilities.Public, first.Visibility);
        Assert.Equal(ProfileVisibilities.Private, second.Visibility);
    }

    [Fact]
    public async Task A_visibility_the_platform_does_not_publish_is_refused()
    {
        await using var host = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();

        var refused = await host.MyProfileAs(cook, profiles => profiles.WriteAsync(
            new WriteProfileViewModel("sam-cooks", "Sam", null, null, "secret"), None));

        Assert.False(refused.Succeeded);
        Assert.Equal(CommunityErrorCodes.ProfileVisibilityInvalid, refused.Error!.Code);
    }

    [Fact]
    public async Task A_private_cook_can_still_be_blocked_and_reported_by_the_name_they_show()
    {
        await using var host = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        var stranger = Guid.CreateVersion7();

        await host.PublishedProfileAsync(cook, "sam-cooks", "Sam");
        await host.WroteProfileAsync(cook, "sam-cooks", "Sam", visibility: ProfileVisibilities.Private);

        // The handle is the only public name a cook has, and a private profile still shows the name beside its
        // content — so there is somebody to block and somebody to report.
        await host.BlockedAsync(stranger, "sam-cooks");
        await host.ReportedAsync(stranger, Domain.Managers.Reports.ReportSubjectKinds.Cook, handle: "sam-cooks");

        var item = await host.QueuedProfileAsync(cook);
        Assert.Equal(1, item!.ReportCount);
    }
}

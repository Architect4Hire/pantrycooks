using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Household.Domain.Managers.Households;
using PantryCooks.Household.Tests.Support;
using static PantryCooks.Household.Tests.Support.HouseholdHost;

namespace PantryCooks.Household.Tests.Households;

/// <summary>Households and who belongs to them (AC-02, RP.5.1).</summary>
public sealed class HouseholdTests : IAsyncLifetime
{
    private readonly Guid robert = Guid.CreateVersion7();
    private readonly Guid sam = Guid.CreateVersion7();
    private readonly Guid alex = Guid.CreateVersion7();

    private HouseholdHost host = null!;

    public async ValueTask InitializeAsync() => host = await CreateAsync();

    public async ValueTask DisposeAsync() => await host.DisposeAsync();

    [Fact]
    public async Task A_new_account_gets_one_personal_household_however_often_it_is_announced()
    {
        Assert.Equal(DeliveryKind.Completed, (await host.RegisteredAsync(robert)).Kind);
        Assert.Equal(DeliveryKind.Completed, (await host.RegisteredAsync(robert)).Kind);

        var only = Assert.Single(await host.ListAsync(robert));
        Assert.Equal((HouseholdKinds.Personal, HouseholdRoles.Owner, 1), (only.Kind, only.Role, only.MemberCount));
        Assert.Single(await host.RowsAsync<HouseholdRoot>());
    }

    [Fact]
    public async Task An_account_from_before_this_service_gets_its_personal_household_on_its_first_read()
    {
        var first = Assert.Single(await host.ListAsync(robert));
        var second = Assert.Single(await host.ListAsync(robert));

        Assert.Equal(first.Slug, second.Slug);

        // And its announcement, when it does arrive, changes nothing.
        Assert.Equal(DeliveryKind.Completed, (await host.RegisteredAsync(robert)).Kind);
        Assert.Single(await host.RowsAsync<HouseholdRoot>());
    }

    [Fact]
    public async Task An_account_id_that_is_not_one_is_dead_lettered()
    {
        host.Caller.Anonymous();
        var delivered = await host.Host.DeliverAsync(
            new Identity.Contracts.AccountRegisteredV1("nobody", host.Host.Clock.UtcNow));

        Assert.Equal(DeliveryKind.DeadLettered, delivered.Kind);
    }

    [Fact]
    public async Task A_personal_household_is_shared_with_nobody_and_left_by_nobody()
    {
        var personal = Assert.Single(await host.ListAsync(robert)).Slug;

        Refused(await host.Invite(robert, personal), HouseholdErrorCodes.PersonalOnly);
        Refused(await host.Leave(robert, personal), HouseholdErrorCodes.PersonalOnly);
        Assert.Equal(1, Succeeded(await host.Read(robert, personal)).MaxMembers);
    }

    [Fact]
    public async Task Whoever_makes_a_household_owns_it_and_is_known_there_by_the_name_they_gave()
    {
        var made = Succeeded(await host.Create(robert, "  The Felkins 👨‍👩‍👧 ", "Robert"));

        Assert.Equal(("The Felkins 👨‍👩‍👧", HouseholdKinds.Shared, HouseholdRoles.Owner), (made.Name, made.Kind, made.Role));
        var you = Assert.Single(made.Members);
        Assert.Equal(("Robert", HouseholdRoles.Owner, true), (you.Name, you.Role, you.IsYou));

        // The address says nothing of the name, which would otherwise be in every history and log it passes through.
        Assert.Equal(HouseholdLimits.SlugLength, made.Slug.Length);
        Assert.DoesNotContain("felkins", made.Slug, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("", "Robert", "name")]
    [InlineData("The Felkins", " ", "yourName")]
    [InlineData("win at prizes.example", "Robert", "name")]
    [InlineData("https://prizes", "Robert", "name")]
    [InlineData("prizes\u3002example", "Robert", "name")]
    [InlineData("The\nFelkins", "Robert", "name")]
    [InlineData("The Felkins", "treboR\u202E", "yourName")]
    public async Task A_name_that_would_misuse_an_invitation_email_is_refused(string name, string yourName, string field) =>
        Refused(await host.Create(robert, name, yourName), HouseholdErrorCodes.Invalid, field);

    [Fact]
    public async Task Names_have_a_length_and_a_dot_alone_is_not_a_web_address()
    {
        Refused(await host.Create(robert, new string('a', 61), new string('b', 51)), HouseholdErrorCodes.Invalid, "name", "yourName");
        Succeeded(await host.Create(robert, "J.R.'s place, no. 5", "J.R."));
    }

    [Fact]
    public async Task An_account_is_in_only_so_many_households()
    {
        await using var small = await CreateAsync(options => options.MaxHouseholdsPerAccount = 2);
        await small.ListAsync(robert);
        await small.SharedAsync(robert);

        Refused(await small.Create(robert, "One more"), HouseholdErrorCodes.TooMany);

        // Joining counts the same as making.
        var other = await small.SharedAsync(sam);
        Refused(await small.Accept(robert, await small.LinkTokenAsync(sam, other)), HouseholdErrorCodes.TooMany);
    }

    [Fact]
    public async Task The_owner_renames_the_household_from_the_version_they_read_and_a_member_does_not()
    {
        var slug = await host.SharedAsync(robert);
        await host.JoinedAsync(robert, slug, sam, "Sam");

        var renamed = Succeeded(await host.Rename(robert, slug, "Elm Street"));

        Assert.Equal(("Elm Street", 2, slug), (renamed.Name, renamed.Version, renamed.Slug));
        Refused(await host.Rename(robert, slug, "Oak Street", version: 1), HouseholdErrorCodes.Stale);
        Refused(await host.Rename(sam, slug, "Sam's", version: 2), HouseholdErrorCodes.OwnerOnly);
    }

    [Fact]
    public async Task A_member_changes_their_own_name_here_and_nowhere_else()
    {
        var slug = await host.SharedAsync(robert);
        var other = await host.SharedAsync(robert, "The boat", "Skipper");
        await host.JoinedAsync(robert, slug, sam, "Sam");

        var read = Succeeded(await host.RenameYourself(robert, slug, "Dad"));

        Assert.Equal(["Dad", "Sam"], read.Members.Select(member => member.Name));
        Assert.Equal("Skipper", Assert.Single(Succeeded(await host.Read(robert, other)).Members).Name);
        Refused(await host.RenameYourself(sam, slug, ""), HouseholdErrorCodes.Invalid, "name");
    }

    [Fact]
    public async Task Only_the_owner_removes_a_member_and_the_removed_person_is_out_at_once()
    {
        var slug = await host.SharedAsync(robert);
        var samHere = await host.JoinedAsync(robert, slug, sam, "Sam");
        var alexHere = await host.JoinedAsync(robert, slug, alex, "Alex");

        Refused(await host.Remove(sam, slug, alexHere.Id), HouseholdErrorCodes.OwnerOnly);
        Refused(await host.Remove(sam, slug, samHere.Id), HouseholdErrorCodes.OwnerOnly);
        Assert.Equal(3, Succeeded(await host.Read(robert, slug)).Members.Count);

        var after = Succeeded(await host.Remove(robert, slug, samHere.Id));

        Assert.Equal(["Robert", "Alex"], after.Members.Select(member => member.Name));
        Refused(await host.Read(sam, slug), HouseholdErrorCodes.NotFound);
        Assert.DoesNotContain(await host.ListAsync(sam), household => household.Slug == slug);
        Assert.Equal(2, (await host.ListAsync(alex)).Single(household => household.Slug == slug).MemberCount);

        // Removed twice is a person who is not there, and the count is not moved again.
        Refused(await host.Remove(robert, slug, samHere.Id), HouseholdErrorCodes.MemberNotFound);
        Assert.Equal(2, (await host.ListAsync(alex)).Single(household => household.Slug == slug).MemberCount);
    }

    [Fact]
    public async Task The_owner_cannot_leave_or_be_removed_while_others_are_in_the_household()
    {
        var slug = await host.SharedAsync(robert);
        await host.JoinedAsync(robert, slug, sam, "Sam");
        var you = Succeeded(await host.Read(robert, slug)).Members.Single(member => member.IsYou);

        Refused(await host.Leave(robert, slug), HouseholdErrorCodes.OwnerMustHandOver);
        Refused(await host.Remove(robert, slug, you.Id), HouseholdErrorCodes.OwnerMustHandOver);

        Assert.Equal(2, (await host.ListAsync(sam)).Single(household => household.Slug == slug).MemberCount);
    }

    [Fact]
    public async Task Handing_over_swaps_the_two_roles_and_cancels_what_the_old_owner_had_invited()
    {
        var slug = await host.SharedAsync(robert);
        var samHere = await host.JoinedAsync(robert, slug, sam, "Sam");
        var token = await host.LinkTokenAsync(robert, slug);

        Refused(await host.HandOver(sam, slug, samHere.Id), HouseholdErrorCodes.OwnerOnly);
        var after = Succeeded(await host.HandOver(robert, slug, samHere.Id));

        Assert.Equal(HouseholdRoles.Member, after.Role);
        Assert.Equal([("Sam", HouseholdRoles.Owner), ("Robert", HouseholdRoles.Member)],
            after.Members.Select(member => (member.Name!, member.Role)));
        Refused(await host.Accept(alex, token), HouseholdErrorCodes.InvitationNotFound);
        Refused(await host.Invite(robert, slug), HouseholdErrorCodes.OwnerOnly);

        // And now the old owner can go.
        Assert.True((await host.Leave(robert, slug)).Succeeded);
        Refused(await host.Read(robert, slug), HouseholdErrorCodes.NotFound);
        Assert.Single(Succeeded(await host.Read(sam, slug)).Members);
    }

    [Fact]
    public async Task Handing_over_to_nobody_or_to_yourself_changes_nothing()
    {
        var slug = await host.SharedAsync(robert);
        await host.JoinedAsync(robert, slug, sam, "Sam");

        var you = Succeeded(await host.Read(robert, slug)).Members.Single(member => member.IsYou);
        await host.Invite(robert, slug);

        Refused(await host.HandOver(robert, slug, Guid.NewGuid()), HouseholdErrorCodes.MemberNotFound);
        Refused(await host.HandOver(robert, slug, you.Id), HouseholdErrorCodes.MemberNotFound);
        Assert.Single(Succeeded(await host.Read(robert, slug)).Invitations);

        Assert.Equal(HouseholdRoles.Owner, Succeeded(await host.Read(robert, slug)).Role);
    }

    [Fact]
    public async Task The_last_person_out_closes_the_household_and_everything_in_it()
    {
        var slug = await host.SharedAsync(robert);
        var token = await host.LinkTokenAsync(robert, slug);

        Assert.True((await host.Leave(robert, slug)).Succeeded);

        Assert.Empty(await host.RowsAsync<HouseholdRoot>());
        Assert.Empty(await host.RowsAsync<HouseholdMember>());
        Assert.Empty(await host.RowsAsync<HouseholdInvitation>());
        Refused(await host.Accept(sam, token), HouseholdErrorCodes.InvitationNotFound);
    }

    [Fact]
    public async Task Every_change_to_who_belongs_is_recorded_with_who_did_it()
    {
        var slug = await host.SharedAsync(robert);
        var samHere = await host.JoinedAsync(robert, slug, sam, "Sam");
        var alexHere = await host.JoinedAsync(robert, slug, alex, "Alex");
        await host.Remove(robert, slug, alexHere.Id);
        await host.HandOver(robert, slug, samHere.Id);
        await host.Leave(robert, slug);

        // A refusal records nothing.
        await host.Leave(alex, slug);

        Assert.Equivalent(
            new[]
            {
                (HouseholdActivityKinds.Created, robert, robert),
                (HouseholdActivityKinds.Joined, sam, sam),
                (HouseholdActivityKinds.Joined, alex, alex),
                (HouseholdActivityKinds.Removed, alex, robert),
                (HouseholdActivityKinds.HandedOver, sam, robert),
                (HouseholdActivityKinds.Left, robert, robert),
            },
            (await host.RowsAsync<HouseholdActivity>())
                .Select(row => (row.Kind, row.SubjectAccountId!.Value, row.ActorAccountId!.Value)),
            strict: true);
    }
}

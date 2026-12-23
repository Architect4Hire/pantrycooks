using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Mail;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Household.Domain.Gateways.Mail;
using PantryCooks.Household.Domain.Managers.Households;
using PantryCooks.Household.Tests.Support;
using static PantryCooks.Household.Tests.Support.HouseholdHost;

namespace PantryCooks.Household.Tests.Households;

/// <summary>Invitations into a shared household: one person, once, for a week (PC-409).</summary>
public sealed class InvitationTests : IAsyncLifetime
{
    private readonly Guid robert = Guid.CreateVersion7();
    private readonly Guid sam = Guid.CreateVersion7();
    private readonly Guid alex = Guid.CreateVersion7();

    private HouseholdHost host = null!;
    private string slug = null!;

    public async ValueTask InitializeAsync()
    {
        host = await CreateAsync();
        slug = await host.SharedAsync(robert);
    }

    public async ValueTask DisposeAsync() => await host.DisposeAsync();

    [Fact]
    public async Task A_link_lets_in_one_person_once()
    {
        var made = Succeeded(await host.Invite(robert, slug));
        Assert.False(made.Emailed);
        var token = TokenOf(made.Link!);

        var preview = Succeeded(await host.Preview(sam, token));
        Assert.Equal(("The Felkins", "Robert", (string?)null), (preview.HouseholdName, preview.InvitedBy, preview.JoinedSlug));
        Refused(await host.Read(sam, slug), HouseholdErrorCodes.NotFound);

        var joined = Succeeded(await host.Accept(sam, token, " Sam "));
        Assert.Equal((slug, HouseholdRoles.Member), (joined.Slug, joined.Role));
        Assert.Equal(["Robert", "Sam"], joined.Members.Select(member => member.Name));

        Refused(await host.Preview(alex, token), HouseholdErrorCodes.InvitationNotFound);
        Refused(await host.Accept(alex, token), HouseholdErrorCodes.InvitationNotFound);
    }

    [Fact]
    public async Task Only_the_hash_of_a_token_is_kept()
    {
        var token = await host.LinkTokenAsync(robert, slug);

        var row = Assert.Single(await host.RowsAsync<HouseholdInvitation>());
        Assert.NotEqual(token, row.TokenHash);
        Assert.Equal(HouseholdSecrets.Hash(token), row.TokenHash);

        // The hash itself opens nothing.
        Refused(await host.Preview(sam, row.TokenHash), HouseholdErrorCodes.InvitationNotFound);
    }

    [Fact]
    public async Task An_emailed_invitation_goes_to_that_address_and_its_link_is_told_to_nobody_else()
    {
        var made = Succeeded(await host.Invite(robert, slug, " sam@example.com "));

        Assert.True(made.Emailed);
        Assert.Null(made.Link);
        Assert.Equal("sam@example.com", made.Invitation.Email);

        var email = Assert.Single(host.Mail.Sent);
        Assert.Equal(("sam@example.com", "Robert", "The Felkins"), (email.To, email.InvitedBy, email.HouseholdName));

        // Whoever opens it first may use it, whichever address their account has (PC-409), and the address goes with it.
        Succeeded(await host.Accept(alex, TokenOf(email.Link), "Alex"));
        Assert.Null(Assert.Single(await host.RowsAsync<HouseholdInvitation>()).InvitedEmail);
    }

    [Fact]
    public async Task A_mail_server_that_is_down_costs_the_email_and_not_the_invitation()
    {
        host.Mail.Down = true;

        var made = Succeeded(await host.Invite(robert, slug, "sam@example.com"));

        Assert.False(made.Emailed);
        Succeeded(await host.Accept(sam, TokenOf(made.Link!)));
    }

    [Theory]
    [InlineData("sam")]
    [InlineData("Sam <sam@example.com>")]
    [InlineData("sam@example.com\r\nBcc: everyone@example.com")]
    public async Task An_address_that_is_not_one_is_refused_and_nothing_is_sent(string email)
    {
        Refused(await host.Invite(robert, slug, email), HouseholdErrorCodes.Invalid, "email");

        Assert.Empty(host.Mail.Sent);
        Assert.Empty(await host.RowsAsync<HouseholdInvitation>());
    }

    [Fact]
    public async Task Only_the_owner_invites_sees_who_was_invited_and_cancels()
    {
        await host.JoinedAsync(robert, slug, sam, "Sam");
        var waiting = Succeeded(await host.Invite(robert, slug, "alex@example.com")).Invitation;

        Refused(await host.Invite(sam, slug), HouseholdErrorCodes.OwnerOnly);
        Refused(await host.Cancel(sam, slug, waiting.Id), HouseholdErrorCodes.OwnerOnly);

        // A member would otherwise read an address nobody gave them.
        Assert.Empty(Succeeded(await host.Read(sam, slug)).Invitations);
        Assert.Equal("alex@example.com", Assert.Single(Succeeded(await host.Read(robert, slug)).Invitations).Email);
    }

    [Fact]
    public async Task A_cancelled_invitation_stops_working_at_once_and_forgets_the_address()
    {
        var made = Succeeded(await host.Invite(robert, slug, "sam@example.com"));
        var token = TokenOf(Assert.Single(host.Mail.Sent).Link);

        Assert.True((await host.Cancel(robert, slug, made.Invitation.Id)).Succeeded);

        Refused(await host.Accept(sam, token), HouseholdErrorCodes.InvitationNotFound);
        Refused(await host.Cancel(robert, slug, made.Invitation.Id), HouseholdErrorCodes.InvitationNotFound);
        Assert.Empty(Succeeded(await host.Read(robert, slug)).Invitations);
        Assert.Null(Assert.Single(await host.RowsAsync<HouseholdInvitation>()).InvitedEmail);
    }

    [Fact]
    public async Task An_invitation_lasts_a_week_and_is_then_deleted()
    {
        Succeeded(await host.Invite(robert, slug, "sam@example.com"));
        var token = TokenOf(Assert.Single(host.Mail.Sent).Link);

        host.Host.Clock.Advance(TimeSpan.FromDays(7) - TimeSpan.FromSeconds(1));
        Succeeded(await host.Preview(sam, token));
        Assert.Equal(1, await host.SweepAsync());    // yesterday's tally, and not the invitation
        Assert.Single(await host.RowsAsync<HouseholdInvitation>());

        host.Host.Clock.Advance(TimeSpan.FromSeconds(1));
        Refused(await host.Accept(sam, token), HouseholdErrorCodes.InvitationNotFound);
        Assert.Empty(Succeeded(await host.Read(robert, slug)).Invitations);

        Assert.Equal(1, await host.SweepAsync());
        Assert.Empty(await host.RowsAsync<HouseholdInvitation>());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nonsense")]
    public async Task A_token_that_was_never_made_gets_the_same_answer_as_a_dead_one(string? token)
    {
        Refused(await host.Preview(sam, token), HouseholdErrorCodes.InvitationNotFound);
        Refused(await host.Accept(sam, token), HouseholdErrorCodes.InvitationNotFound);
    }

    [Fact]
    public async Task Somebody_already_in_the_household_uses_nothing_up()
    {
        await host.JoinedAsync(robert, slug, sam, "Sam");
        var token = await host.LinkTokenAsync(robert, slug);

        Assert.Equal(slug, Succeeded(await host.Preview(sam, token)).JoinedSlug);
        Assert.Equal(2, Succeeded(await host.Accept(sam, token, null)).Members.Count);

        // The owner's own link, opened by the owner, is the same.
        Assert.Equal(HouseholdRoles.Owner, Succeeded(await host.Accept(robert, token, null)).Role);
        Succeeded(await host.Accept(alex, token, "Alex"));
    }

    [Fact]
    public async Task Joining_needs_a_name_and_a_refused_name_uses_nothing_up()
    {
        var token = await host.LinkTokenAsync(robert, slug);

        Refused(await host.Accept(sam, token, " "), HouseholdErrorCodes.Invalid, "yourName");

        Succeeded(await host.Accept(sam, token, "Sam"));
    }

    [Fact]
    public async Task A_full_household_takes_nobody_else_and_the_invitation_is_not_used_up()
    {
        await using var small = await CreateAsync(options => options.MaxMembers = 2);
        var home = await small.SharedAsync(robert);
        var first = await small.LinkTokenAsync(robert, home);
        var second = await small.LinkTokenAsync(robert, home);
        var samHere = Succeeded(await small.Accept(sam, first, "Sam")).Members.Single(member => member.IsYou);

        Refused(await small.Accept(alex, second, "Alex"), HouseholdErrorCodes.Full);
        Refused(await small.Invite(robert, home), HouseholdErrorCodes.Full);

        Succeeded(await small.Remove(robert, home, samHere.Id));
        Succeeded(await small.Accept(alex, second, "Alex"));
    }

    [Fact]
    public async Task An_account_makes_only_so_many_a_day_and_closing_a_household_does_not_buy_more()
    {
        await using var small = await CreateAsync(options => options.MaxInvitationsADay = 2);
        var first = await small.SharedAsync(robert);
        await small.LinkTokenAsync(robert, first);
        small.Host.Clock.Advance(TimeSpan.FromHours(1));
        await small.LinkTokenAsync(robert, first);
        await small.Leave(robert, first);

        var second = await small.SharedAsync(robert, "Another");
        var refused = Refused(await small.Invite(robert, second), HouseholdErrorCodes.InvitationsExhausted);
        Assert.Equal(small.Host.Clock.UtcNow + TimeSpan.FromHours(23), refused.Extensions![ProblemResults.RetryAtExtension]);

        // Somebody else's allowance is their own.
        await small.LinkTokenAsync(sam, await small.SharedAsync(sam));

        small.Host.Clock.Advance(TimeSpan.FromHours(23));
        await small.LinkTokenAsync(robert, second);
    }

    [Fact]
    public void The_email_carries_the_link_in_its_fragment_and_nothing_anybody_typed_in_its_subject()
    {
        var options = new InvitationMailOptions { LinkBaseUrl = new Uri("https://pantrycooks.test/ignored/path") };
        var gateway = new InvitationMailGateway(Options.Create(options), NullLogger<InvitationMailGateway>.Instance);
        var link = gateway.LinkFor("tok-en_1");

        using var mime = InvitationMailGateway.Compose(
            new InvitationEmail(
                "sam@example.com", "Robert", "The Felkins", link, new DateTimeOffset(2026, 12, 28, 9, 0, 0, TimeSpan.Zero)),
            options);

        Assert.Equal("https://pantrycooks.test/app/households/join#token=tok-en_1", link);
        Assert.Equal("sam@example.com", Assert.Single(mime.To.Mailboxes).Address);
        Assert.DoesNotContain("Felkins", mime.Subject, StringComparison.Ordinal);
        Assert.Contains(link, mime.TextBody, StringComparison.Ordinal);
        Assert.Contains("28 December 2026", mime.TextBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_mail_server_that_is_missing_or_unreachable_is_reported_and_never_thrown()
    {
        var options = Options.Create(new InvitationMailOptions { LinkBaseUrl = new Uri("https://pantrycooks.test") });
        var email = new InvitationEmail("sam@example.com", "Robert", "The Felkins", "https://x", DateTimeOffset.UnixEpoch);
        var logger = NullLogger<InvitationMailGateway>.Instance;

        Assert.False(await new InvitationMailGateway(options, logger).SendAsync(email, CancellationToken.None));
        Assert.False(await new InvitationMailGateway(options, logger, SmtpEndpoint.Parse("Endpoint=smtp://127.0.0.1:1"))
            .SendAsync(email, CancellationToken.None));

        // What a log would print of it.
        Assert.Equal(nameof(InvitationEmail), email.ToString());
    }
}

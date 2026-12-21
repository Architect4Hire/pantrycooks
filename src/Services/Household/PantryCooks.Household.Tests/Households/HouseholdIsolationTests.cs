using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.Household.Domain;
using PantryCooks.Household.Domain.Facade;
using PantryCooks.Household.Domain.Managers.Households;
using PantryCooks.Household.Domain.Managers.Tenancy;
using PantryCooks.Household.Tests.Support;
using static PantryCooks.Household.Tests.Support.HouseholdHost;

namespace PantryCooks.Household.Tests.Households;

/// <summary>
/// Household A and Household B (<c>.claude/rules/tenancy.md</c>, "Required tests"): neither reads, lists, changes or
/// even learns of the other, and the filter that keeps them apart covers every table a later prompt adds.
/// </summary>
/// <remarks>Robert owns A, Alex owns B, and Sam is an ordinary member of both, which is who a leak would run through.</remarks>
public sealed class HouseholdIsolationTests : IAsyncLifetime
{
    private readonly Guid robert = Guid.CreateVersion7();
    private readonly Guid alex = Guid.CreateVersion7();
    private readonly Guid sam = Guid.CreateVersion7();

    private HouseholdHost host = null!;
    private string a = null!;
    private string b = null!;

    public async ValueTask InitializeAsync()
    {
        host = await CreateAsync();
        a = await host.SharedAsync(robert, "Household A", "Robert");
        b = await host.SharedAsync(alex, "Household B", "Alex");
        await host.JoinedAsync(robert, a, sam, "Sam in A");
        await host.JoinedAsync(alex, b, sam, "Sam in B");
    }

    public async ValueTask DisposeAsync() => await host.DisposeAsync();

    [Fact]
    public async Task A_household_the_caller_is_not_in_answers_as_one_that_does_not_exist()
    {
        var theirs = Refused(await host.Read(robert, b), HouseholdErrorCodes.NotFound);
        var nobodys = Refused(await host.Read(robert, "bcdfghjkmnpq"), HouseholdErrorCodes.NotFound);
        var malformed = Refused(await host.Read(robert, "../household"), HouseholdErrorCodes.NotFound);

        Assert.Equivalent(nobodys, theirs, strict: true);
        Assert.Equivalent(nobodys, malformed, strict: true);
    }

    [Fact]
    public async Task Every_operation_on_the_other_household_is_refused_before_it_starts()
    {
        var samInB = Succeeded(await host.Read(alex, b)).Members.Single(member => member.Name == "Sam in B");
        var waitingInB = Succeeded(await host.Invite(alex, b)).Invitation;

        Refused(await host.Rename(robert, b, "Mine now"), HouseholdErrorCodes.NotFound);
        Refused(await host.RenameYourself(robert, b, "Robert"), HouseholdErrorCodes.NotFound);
        Refused(await host.Remove(robert, b, samInB.Id), HouseholdErrorCodes.NotFound);
        Refused(await host.HandOver(robert, b, samInB.Id), HouseholdErrorCodes.NotFound);
        Refused(await host.Leave(robert, b), HouseholdErrorCodes.NotFound);
        Refused(await host.Invite(robert, b), HouseholdErrorCodes.NotFound);
        Refused(await host.Cancel(robert, b, waitingInB.Id), HouseholdErrorCodes.NotFound);

        var untouched = Succeeded(await host.Read(alex, b));
        Assert.Equal(("Household B", 2, 1), (untouched.Name, untouched.Members.Count, untouched.Invitations.Count));
    }

    [Fact]
    public async Task An_id_from_the_other_household_finds_nothing_in_this_one()
    {
        // Robert is the owner here, so nothing but the household stops him.
        var samInB = Succeeded(await host.Read(alex, b)).Members.Single(member => member.Name == "Sam in B");
        var waitingInB = Succeeded(await host.Invite(alex, b)).Invitation;

        Refused(await host.Remove(robert, a, samInB.Id), HouseholdErrorCodes.MemberNotFound);
        Refused(await host.HandOver(robert, a, samInB.Id), HouseholdErrorCodes.MemberNotFound);
        Refused(await host.Cancel(robert, a, waitingInB.Id), HouseholdErrorCodes.InvitationNotFound);

        Assert.Equal(2, Succeeded(await host.Read(alex, b)).Members.Count);
        Assert.Equal(HouseholdRoles.Owner, Succeeded(await host.Read(robert, a)).Role);
        Assert.Equal((2, 2), ((await host.ListAsync(robert)).Single(row => row.Slug == a).MemberCount,
            (await host.ListAsync(alex)).Single(row => row.Slug == b).MemberCount));
    }

    [Fact]
    public async Task Somebody_in_both_sees_each_one_alone()
    {
        Assert.Equal(["Robert", "Sam in A"], Succeeded(await host.Read(sam, a)).Members.Select(member => member.Name));
        Assert.Equal(["Alex", "Sam in B"], Succeeded(await host.Read(sam, b)).Members.Select(member => member.Name));

        var mine = await host.ListAsync(sam);
        Assert.Equal([HouseholdKinds.Personal, "Household A", "Household B"],
            mine.Select(row => row.Kind == HouseholdKinds.Personal ? row.Kind : row.Name));
        Assert.DoesNotContain(await host.ListAsync(robert), row => row.Slug == b);
    }

    [Fact]
    public async Task A_bare_query_inside_a_household_returns_that_household_alone()
    {
        await host.Invite(robert, a);
        await host.Invite(alex, b);
        host.Caller.SignedIn(sam);

        // No Where of any kind: what a feature that forgot one would run.
        var seen = await host.Host.InScopeAsync(async provider =>
        {
            Assert.True((await provider.GetRequiredService<IHouseholdAccessFacade>().EnterAsync(a, CancellationToken.None)).Succeeded);
            var context = provider.GetRequiredService<HouseholdDbContext>();
            var here = provider.GetRequiredService<IHouseholdContext>().Current!.HouseholdId;
            return (
                Here: here,
                Households: await context.Households.Select(row => row.Id).ToListAsync(),
                Members: await context.HouseholdMembers.Select(row => row.HouseholdId).ToListAsync(),
                Invitations: await context.HouseholdInvitations.Select(row => row.HouseholdId).ToListAsync(),
                Activity: await context.HouseholdActivity.Select(row => row.HouseholdId).ToListAsync(),
                Made: await context.InvitationsMade.CountAsync());
        });

        Assert.Equal([seen.Here], seen.Households);
        Assert.Equal([seen.Here, seen.Here], seen.Members);
        Assert.Equal([seen.Here, seen.Here], seen.Invitations);
        Assert.Equal([seen.Here, seen.Here], seen.Activity);
        Assert.Equal(0, seen.Made);
    }

    [Fact]
    public async Task Nobody_sees_anything_before_entering_but_their_own_places()
    {
        host.Caller.SignedIn(robert);
        Assert.Equal((1, 1, 0, 0), await BareCountsAsync());

        // A service acting for somebody is not that person, and a consumer is nobody at all.
        host.Caller.Anonymous();
        Assert.Equal((0, 0, 0, 0), await BareCountsAsync());

        Task<(int, int, int, int)> BareCountsAsync() => host.Host.QueryAsync(async context => (
            await context.Households.CountAsync(),
            await context.HouseholdMembers.CountAsync(),
            await context.HouseholdInvitations.CountAsync(),
            await context.HouseholdActivity.CountAsync()));
    }

    [Fact]
    public async Task A_row_for_another_household_or_another_account_is_never_written()
    {
        var other = (await host.RowsAsync<HouseholdRoot>()).Single(row => row.Slug == b).Id;

        await RefusesAsync(context => context.HouseholdActivity.Add(
            new HouseholdActivity { Id = Guid.NewGuid(), HouseholdId = other, Kind = "joined" }));
        await RefusesAsync(context => context.HouseholdMembers.Add(
            new HouseholdMember { Id = Guid.NewGuid(), HouseholdId = other, AccountId = robert }));
        await RefusesAsync(context => context.Households.Attach(new HouseholdRoot { Id = other }).Entity.Name = "Mine");
        await RefusesAsync(context => context.HouseholdMembers.Remove(new HouseholdMember { Id = Guid.NewGuid(), HouseholdId = other }));
        await RefusesAsync(context => context.InvitationsMade.Add(new InvitationMade { Id = Guid.NewGuid(), AccountId = alex }));

        async Task RefusesAsync(Action<HouseholdDbContext> write)
        {
            host.Caller.SignedIn(robert);
            await Assert.ThrowsAsync<InvalidOperationException>(() => host.Host.InScopeAsync(async provider =>
            {
                await provider.GetRequiredService<IHouseholdAccessFacade>().EnterAsync(a, CancellationToken.None);
                var context = provider.GetRequiredService<HouseholdDbContext>();
                write(context);
                await context.SaveChangesAsync();
            }));
        }
    }

    [Fact]
    public async Task One_request_acts_in_one_household()
    {
        host.Caller.SignedIn(sam);
        await host.Host.InScopeAsync(async provider =>
        {
            var access = provider.GetRequiredService<IHouseholdAccessFacade>();
            var context = provider.GetRequiredService<HouseholdContext>();
            Assert.True((await access.EnterAsync(a, CancellationToken.None)).Succeeded);
            var entered = context.Current!;

            // Sam is in B too, but from inside A it cannot even be looked up.
            Refused(await access.EnterAsync(b, CancellationToken.None), HouseholdErrorCodes.NotFound);
            Assert.Same(entered, context.Current);
            Assert.Throws<InvalidOperationException>(() => context.Enter(entered with { HouseholdId = Guid.NewGuid() }));
        });
    }

    [Fact]
    public async Task Every_household_owned_table_is_filtered_and_indexed_by_its_household()
    {
        await host.Host.QueryAsync(context =>
        {
            var owned = context.Model.GetEntityTypes()
                .Where(type => typeof(IHouseholdOwned).IsAssignableFrom(type.ClrType)).ToList();

            Assert.NotEmpty(owned);
            Assert.All(owned, type =>
            {
                Assert.NotEmpty(type.GetDeclaredQueryFilters());
                Assert.Contains(type.GetIndexes(), index => index.Properties[0].Name == nameof(IHouseholdOwned.HouseholdId));
            });

            // And a table with a household key that forgot to say it is household-owned.
            Assert.DoesNotContain(context.Model.GetEntityTypes(), type =>
                type.ClrType.Namespace!.StartsWith("PantryCooks.Household.", StringComparison.Ordinal)
                && type.FindProperty(nameof(IHouseholdOwned.HouseholdId)) is not null
                && !typeof(IHouseholdOwned).IsAssignableFrom(type.ClrType));
            return Task.FromResult(true);
        });
    }
}

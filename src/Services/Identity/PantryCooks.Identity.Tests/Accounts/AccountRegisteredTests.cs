using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Identity.Tests.Support;

namespace PantryCooks.Identity.Tests.Accounts;

/// <summary>
/// <c>Identity.AccountRegistered.v1</c> (RP.5.1): written with the account and only with it, so Household never gives a
/// personal household to an account that does not exist, or misses one that does.
/// </summary>
public sealed class AccountRegisteredTests : IAsyncLifetime
{
    private const string EventType = "Identity.AccountRegistered.v1";

    private IdentityHost identity = null!;

    public async ValueTask InitializeAsync() => identity = await IdentityHost.CreateAsync();

    public async ValueTask DisposeAsync() => await identity.DisposeAsync();

    [Fact]
    public async Task A_new_account_is_announced_by_its_opaque_id_and_nothing_of_the_person()
    {
        Assert.True((await identity.RegisterAsync("sam@example.com", name: "Samantha")).Succeeded);

        var accountId = await identity.Host.QueryAsync(context => context.Accounts.Select(account => account.Id).SingleAsync());
        var announced = Assert.Single(await RegistrationsAsync());

        Assert.Equal(("identity-events", accountId.ToString()), (announced.Destination, announced.AccountId));
        Assert.DoesNotContain("example.com", announced.Body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Samantha", announced.Body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task An_account_that_was_not_created_is_not_announced()
    {
        // A duplicate and a password that is too short. The second would otherwise leave its message tracked for the next
        // save to publish.
        await identity.RegisterAsync("sam@example.com");
        await identity.RegisterAsync("sam@example.com");
        await identity.RegisterAsync("alex@example.com", password: "short");

        Assert.Single(await RegistrationsAsync());
        Assert.Equal(1, await identity.Host.QueryAsync(context => context.Accounts.CountAsync()));
    }

    private async Task<List<OutboxRow>> RegistrationsAsync() =>
        [.. (await identity.Host.OutboxAsync()).Where(row => row.EventType == EventType)];
}

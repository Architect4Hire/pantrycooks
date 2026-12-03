using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Identity.Api.Controllers;
using PantryCooks.Identity.Contracts;
using PantryCooks.Identity.Domain;
using PantryCooks.Identity.Domain.Gateways;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Tests.Support;

namespace PantryCooks.Identity.Tests.Accounts;

/// <summary>
/// The external account id PF-01 reserves (PC-40): every account has one from registration, it is random, unique and
/// never changes, and nothing outside Identity is given it yet.
/// </summary>
public sealed class ExternalAccountIdTests : IAsyncLifetime
{
    private IdentityHost identity = null!;

    public async ValueTask InitializeAsync() => identity = await IdentityHost.CreateAsync();

    public ValueTask DisposeAsync() => identity.DisposeAsync();

    private Task<Account> AccountAsync(string email) =>
        identity.Host.QueryAsync(context => context.Accounts.AsNoTracking().SingleAsync(account => account.Email == email));

    [Fact]
    public async Task Every_new_account_gets_its_own_random_external_id_that_is_not_its_account_id()
    {
        await identity.RegisterAsync("a@example.com");
        await identity.RegisterAsync("b@example.com");

        var a = await AccountAsync("a@example.com");
        var b = await AccountAsync("b@example.com");

        Assert.NotEqual(Guid.Empty, a.ExternalAccountId);
        Assert.NotEqual(a.Id, a.ExternalAccountId);
        Assert.NotEqual(a.ExternalAccountId, b.ExternalAccountId);

        // Random, not time-ordered like the AccountId: it says nothing about when the account was made.
        Assert.Equal(4, a.ExternalAccountId.Version);
        Assert.Equal(4, b.ExternalAccountId.Version);
    }

    [Fact]
    public async Task The_external_id_stays_the_same_through_confirmation_password_change_and_reset()
    {
        await identity.RegisterAsync("sam@example.com");
        var issued = (await AccountAsync("sam@example.com")).ExternalAccountId;

        await identity.ConfirmAsync("sam@example.com");
        var accountId = (await AccountAsync("sam@example.com")).Id;
        identity.Caller.SignedIn(accountId);
        Assert.True((await identity.Accounts(accounts => accounts.ChangePasswordAsync(
            new ChangePasswordViewModel(IdentityHost.Password, "a brand new passphrase"), CancellationToken.None))).Succeeded);

        await identity.Accounts(accounts => accounts.RequestPasswordResetAsync(
            new AccountEmailViewModel("sam@example.com"), CancellationToken.None));
        var token = identity.Messages.Last(AccountMessageKind.PasswordReset, "sam@example.com").Token;
        Assert.True((await identity.Accounts(accounts => accounts.CompletePasswordResetAsync(
            new CompletePasswordResetViewModel("sam@example.com", token, "yet another passphrase"), CancellationToken.None))).Succeeded);

        Assert.Equal(issued, (await AccountAsync("sam@example.com")).ExternalAccountId);
    }

    [Fact]
    public async Task An_update_that_changes_the_external_id_is_refused_and_saves_nothing()
    {
        await identity.RegisterAsync("sam@example.com");
        var before = await AccountAsync("sam@example.com");

        await identity.Host.InScopeAsync(async provider =>
        {
            var users = provider.GetRequiredService<UserManager<Account>>();
            var account = await users.FindByIdAsync(before.Id.ToString());
            account!.ExternalAccountId = Guid.NewGuid();
            account.DisplayName = "Someone else";

            await Assert.ThrowsAsync<InvalidOperationException>(() => users.UpdateAsync(account));
        });

        var after = await AccountAsync("sam@example.com");
        Assert.Equal(before.ExternalAccountId, after.ExternalAccountId);
        Assert.Equal(before.DisplayName, after.DisplayName);
    }

    [Fact]
    public async Task Two_accounts_cannot_hold_the_same_external_id()
    {
        await identity.RegisterAsync("a@example.com");
        var a = await AccountAsync("a@example.com");

        await identity.Host.InScopeAsync(async provider =>
        {
            var context = provider.GetRequiredService<IdentityDbContext>();
            context.Accounts.Add(new Account
            {
                Id = Guid.CreateVersion7(identity.Host.Clock.UtcNow),
                ExternalAccountId = a.ExternalAccountId,
                UserName = "b@example.com",
                NormalizedUserName = "B@EXAMPLE.COM",
                Email = "b@example.com",
                NormalizedEmail = "B@EXAMPLE.COM",
                DisplayName = "B",
                CreatedAt = identity.Host.Clock.UtcNow,
            });

            await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync(TestContext.Current.CancellationToken));
        });
    }

    [Fact]
    public void No_type_that_leaves_the_service_carries_the_external_id_yet()
    {
        // Reserved, not published: the linking work is the first to hand it out, and only to a product the person
        // linked (PC-39). Every exported type of the Api and Contracts assemblies, and every model the Domain exports,
        // is read rather than a list of names; only the EF entity itself may hold it.
        var leaving = typeof(SessionAccount).Assembly.GetExportedTypes()
            .Concat(typeof(AccountController).Assembly.GetExportedTypes())
            .Concat(typeof(IdentityDbContext).Assembly.GetExportedTypes().Where(type => type != typeof(Account)));

        var carriers = leaving
            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            .Where(property => property.Name.Contains("External", StringComparison.OrdinalIgnoreCase))
            .Select(property => $"{property.DeclaringType!.Name}.{property.Name}");

        Assert.Empty(carriers);
    }

    [Theory]
    [InlineData("openapi-v1.json")]
    [InlineData("events-v1.json")]
    public void No_reviewed_contract_names_the_external_id(string snapshot)
    {
        var text = File.ReadAllText(EventContract.SnapshotPath(ThisFile(), snapshot));

        Assert.DoesNotContain("external", text, StringComparison.OrdinalIgnoreCase);
    }

    private static string ThisFile([CallerFilePath] string path = "") => path;
}

/// <summary>
/// The migration that reserves the id (PC-40), read as SQL Server would run it, without a database: accounts made
/// before it each get their own random id before the column becomes required and unique.
/// </summary>
public sealed class ExternalAccountIdMigrationTests
{
    private static IdentityDbContext SqlServerContext() => new IdentityDesignTimeFactory().CreateDbContext([]);

    [Fact]
    public void The_migrations_match_the_model()
    {
        using var context = SqlServerContext();

        Assert.False(context.Database.HasPendingModelChanges());
    }

    [Fact]
    public void Existing_accounts_are_each_given_a_random_id_before_the_column_is_required_and_unique()
    {
        using var context = SqlServerContext();
        var migrator = context.GetService<IMigrator>();
        var migrations = context.Database.GetMigrations().ToList();
        var reserving = migrations.Single(name => name.EndsWith("_ExternalAccountId", StringComparison.Ordinal));
        var before = migrations[migrations.IndexOf(reserving) - 1];

        var script = migrator.GenerateScript(before, reserving);

        var added = script.IndexOf("ADD [ExternalAccountId] uniqueidentifier NULL", StringComparison.Ordinal);
        var backfilled = script.IndexOf("SET [ExternalAccountId] = NEWID() WHERE [ExternalAccountId] IS NULL", StringComparison.Ordinal);
        var required = script.IndexOf("ALTER COLUMN [ExternalAccountId] uniqueidentifier NOT NULL", StringComparison.Ordinal);
        var unique = script.IndexOf("CREATE UNIQUE INDEX [ExternalAccountIdIndex]", StringComparison.Ordinal);

        Assert.True(added >= 0 && backfilled > added && required > backfilled && unique > required, script);
        Assert.DoesNotContain("00000000-0000-0000-0000-000000000000", script, StringComparison.Ordinal);
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.Identity.Contracts;
using PantryCooks.Identity.Domain.Gateways;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Tests.Support;

namespace PantryCooks.Identity.Tests.Accounts;

/// <summary>
/// The form an account id takes outside PantryCooks (PF-01, PC-40). The owner reserved the account's own id as the
/// Pantry family subject, so these hold the one spelling the product issues.
/// </summary>
public class FamilySubjectFormatTests
{
    [Fact]
    public void A_subject_is_the_account_id_hyphenated_and_lower_case()
    {
        var accountId = new Guid("0193A6C0-1111-7000-8000-00000000ABCD");

        Assert.Equal("0193a6c0-1111-7000-8000-00000000abcd", PantryFamilyAccount.Subject(accountId));
    }

    [Fact]
    public void A_subject_this_product_wrote_reads_back_as_the_same_account()
    {
        var accountId = Guid.CreateVersion7();

        Assert.True(PantryFamilyAccount.TryParseSubject(PantryFamilyAccount.Subject(accountId), out var read));
        Assert.Equal(accountId, read);
    }

    /// <summary>
    /// Only the hyphenated form is a subject. The other spellings of the same <see cref="Guid"/> are refused, so two
    /// products cannot record a link against ids they write differently.
    /// </summary>
    [Theory]
    [InlineData("0193a6c011117000800000000000abcd")]
    [InlineData("{0193a6c0-1111-7000-8000-00000000abcd}")]
    [InlineData("(0193a6c0-1111-7000-8000-00000000abcd)")]
    [InlineData("0193a6c0-1111-7000-8000-00000000abcd ")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("not-a-subject")]
    [InlineData("")]
    [InlineData(null)]
    public void Anything_else_is_not_a_subject(string? candidate)
    {
        Assert.False(PantryFamilyAccount.TryParseSubject(candidate, out var read));
        Assert.Equal(Guid.Empty, read);
    }

    /// <summary>
    /// The one tolerance, so a sibling product that upper-cases the subject it was given still reads back the same
    /// account. Everything else about the spelling is exact.
    /// </summary>
    [Fact]
    public void A_subject_in_upper_case_is_still_the_same_account()
    {
        var accountId = new Guid("0193a6c0-1111-7000-8000-00000000abcd");

        Assert.True(PantryFamilyAccount.TryParseSubject("0193A6C0-1111-7000-8000-00000000ABCD", out var read));
        Assert.Equal(accountId, read);
    }

    [Fact]
    public void The_product_names_itself_so_a_link_says_which_product_a_subject_belongs_to() =>
        Assert.Equal("pantrycooks", PantryFamilyAccount.ProductName);
}

/// <summary>
/// The invariants a later Pantry family link rests on (PC-41). Two of the three are testable here: the subject never
/// moves, and one address belongs to one account whatever its confirmation state — the latter enforced by the
/// database, since the link joins on the address. "Never reissued" has no erasure path to test against yet.
/// </summary>
public sealed class FamilySubjectInvariantTests : IAsyncLifetime
{
    private const string NewPassword = "a different correct horse";

    private IdentityHost identity = null!;

    public async ValueTask InitializeAsync() => identity = await IdentityHost.CreateAsync();

    public ValueTask DisposeAsync() => identity.DisposeAsync();

    [Fact]
    public async Task An_accounts_subject_survives_confirmation_a_reset_and_a_password_change()
    {
        var accountId = await identity.ConfirmedAccountAsync("sam@example.com");
        var subject = PantryFamilyAccount.Subject(accountId);

        await identity.Accounts(accounts => accounts.RequestPasswordResetAsync(
            new AccountEmailViewModel("sam@example.com"), CancellationToken.None));
        var reset = await identity.Accounts(accounts => accounts.CompletePasswordResetAsync(
            new CompletePasswordResetViewModel(
                "sam@example.com",
                identity.Messages.Last(AccountMessageKind.PasswordReset, "sam@example.com").Token,
                NewPassword),
            CancellationToken.None));
        Assert.True(reset.Succeeded);

        identity.Caller.SignedIn(accountId);
        var changed = await identity.Accounts(accounts => accounts.ChangePasswordAsync(
            new ChangePasswordViewModel(NewPassword, IdentityHost.Password), CancellationToken.None));
        Assert.True(changed.Succeeded);

        var account = await identity.Host.QueryAsync(context => context.Accounts.SingleAsync());
        Assert.Equal(accountId, account.Id);
        Assert.Equal(subject, PantryFamilyAccount.Subject(account.Id));
    }

    /// <summary>
    /// Uniqueness is the database's, on the address itself and not only on the user name that happens to equal it.
    /// This writes straight through the context, as a future change-of-address flow or an import would, so the
    /// validator in <c>UserManager</c> cannot be what passes the test.
    /// </summary>
    [Fact]
    public async Task One_address_cannot_belong_to_two_accounts_even_under_different_user_names()
    {
        await identity.ConfirmedAccountAsync("sam@example.com");

        var clash = await Assert.ThrowsAnyAsync<DbUpdateException>(() => identity.Host.InScopeAsync(async provider =>
        {
            var context = provider.GetRequiredService<Domain.IdentityDbContext>();
            context.Accounts.Add(new Account
            {
                Id = Guid.CreateVersion7(),
                UserName = "someone.else@example.com",
                NormalizedUserName = "SOMEONE.ELSE@EXAMPLE.COM",
                Email = "sam@example.com",
                NormalizedEmail = "SAM@EXAMPLE.COM",
                DisplayName = "Not Sam",
                CreatedAt = DateTimeOffset.UtcNow,
            });

            return await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }));

        Assert.NotNull(clash);
        Assert.Equal(1, await identity.Host.QueryAsync(context => context.Accounts.CountAsync()));
    }

    /// <summary>
    /// The account a person reads carries their address, name and roles and no id (PC-42). This is the one exposure
    /// this suite can speak for: the id <b>is</b> carried internally, in the gateway's session ticket and in every
    /// user token's <c>sub</c>, and those are the gateway's to test.
    /// </summary>
    [Fact]
    public async Task The_account_a_person_reads_carries_no_subject()
    {
        var accountId = await identity.ConfirmedAccountAsync("sam@example.com");
        identity.Caller.SignedIn(accountId);

        var account = (await identity.Accounts(accounts => accounts.GetOwnAccountAsync(CancellationToken.None))).Value!;

        Assert.DoesNotContain(
            nameof(Account.Id),
            typeof(AccountServiceModel).GetProperties().Select(property => property.Name));
        Assert.DoesNotContain(PantryFamilyAccount.Subject(accountId), System.Text.Json.JsonSerializer.Serialize(account));
    }
}

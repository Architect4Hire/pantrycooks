using Microsoft.AspNetCore.Identity;

namespace PantryCooks.Identity.Domain.Managers.Accounts;

/// <summary>
/// A PantryCooks account: an ASP.NET Core Identity user whose id is the platform's <c>AccountId</c>, the opaque id
/// every other service knows the person by (<c>.claude/rules/services.md</c>, "Data ownership"). Its user name is
/// its email address. Local accounts only: there is no external login (PC-31).
/// </summary>
/// <remarks>
/// The id is also the account's **Pantry family subject** (PF-01, PC-40): the id a later link to a PantryPress or
/// CreatorPantry account will be written against, so no migration is needed to add one. Three invariants hold it,
/// and a change to any of them is a change to that reserved contract:
/// <list type="bullet">
/// <item>It is assigned once, server-side, at registration, and is never accepted from a request.</item>
/// <item>It never changes — confirming an address, resetting or changing a password all leave it alone.</item>
/// <item>It is never reissued. An erased account's id is not given to another person (RP.0.8 keeps the row or its
/// tombstone for exactly this reason).</item>
/// </list>
/// The id is already carried **inside** the platform — the gateway's session ticket holds it, and so does the
/// <c>sub</c> of every user token — so reserving it adds no internal exposure. What it must not reach is the
/// browser, a public response, an event or another product; written for a sibling product only through
/// <see cref="PantryCooks.Identity.Contracts.PantryFamilyAccount"/>, which nothing calls yet (PC-42).
/// </remarks>
public sealed class Account : IdentityUser<Guid>
{
    /// <summary>The name to greet the person by, as they typed it.</summary>
    public string DisplayName { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When a confirmation link was last sent, for <see cref="AccountPolicy.LinkCooldown"/>.</summary>
    public DateTimeOffset? ConfirmationLinkSentAt { get; set; }

    /// <summary>When a reset link was last sent, for <see cref="AccountPolicy.LinkCooldown"/>.</summary>
    public DateTimeOffset? ResetLinkSentAt { get; set; }

    /// <summary>
    /// When the account was deleted (RP.0.8, AC-05). Set, the row is a <strong>tombstone</strong>: it holds its
    /// id and this instant and nothing else — no address, no name, no password hash — so the id is never issued
    /// to another person (PC-40) while the address is free to sign up with again.
    /// </summary>
    /// <remarks>
    /// Nothing may read a tombstone as an account: every query goes through
    /// <see cref="AccountQueries.Living"/>, and the two paths that cannot (ASP.NET Core Identity's own
    /// <c>UserManager</c> lookups) check it themselves. A session held when the account was deleted ends at the
    /// gateway's next revalidation, because the erasure rotates the security stamp.
    /// </remarks>
    public DateTimeOffset? DeletedAt { get; set; }
}

/// <summary>
/// The one definition of "an account that still exists". A deleted account leaves a tombstone row, so a query
/// that forgets this reads a deleted person as a live one with no address.
/// </summary>
public static class AccountQueries
{
    public static IQueryable<Account> Living(this IQueryable<Account> accounts)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        return accounts.Where(account => account.DeletedAt == null);
    }

    /// <summary>For the paths that hold the entity rather than a query: <c>UserManager</c>'s lookups.</summary>
    public static Account? Living(this Account? account) => account is { DeletedAt: null } ? account : null;
}

/// <summary>
/// The platform roles (<c>.claude/rules/auth.md</c>, "Identity"). Each is assigned explicitly and none implies
/// another or any household membership. Seeded by the migration with fixed ids so every environment agrees.
/// </summary>
public static class PlatformRoles
{
    public const string Moderator = "Moderator";
    public const string Editor = "Editor";
    public const string TestKitchen = "TestKitchen";
    public const string PlatformAdmin = "PlatformAdmin";

    public static readonly IReadOnlyList<(Guid Id, string Name)> All =
    [
        (new Guid("0193a6c0-0000-7000-8000-000000000001"), Moderator),
        (new Guid("0193a6c0-0000-7000-8000-000000000002"), Editor),
        (new Guid("0193a6c0-0000-7000-8000-000000000003"), TestKitchen),
        (new Guid("0193a6c0-0000-7000-8000-000000000004"), PlatformAdmin),
    ];
}

using Microsoft.AspNetCore.Identity;
using PantryCooks.BuildingBlocks.Auth;

namespace PantryCooks.Identity.Domain.Managers.Accounts;

/// <summary>
/// A PantryCooks account: an ASP.NET Core Identity user whose id is the platform's <c>AccountId</c>, the opaque id
/// every other service knows the person by (<c>.claude/rules/services.md</c>, "Data ownership"). Its user name is
/// its email address. Local accounts only: there is no external login (PC-31).
/// </summary>
public sealed class Account : IdentityUser<Guid>
{
    /// <summary>The name to greet the person by, as they typed it.</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// The id another Pantry product will know this account by once the person links the two (PC-40): random,
    /// unique, set at registration and never changed or reused. It is deliberately not the <c>AccountId</c>, which
    /// stays inside PantryCooks. No route returns it until the linking prompt does.
    /// </summary>
    public Guid ExternalAccountId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When a confirmation link was last sent, for <see cref="AccountPolicy.LinkCooldown"/>.</summary>
    public DateTimeOffset? ConfirmationLinkSentAt { get; set; }

    /// <summary>When a reset link was last sent, for <see cref="AccountPolicy.LinkCooldown"/>.</summary>
    public DateTimeOffset? ResetLinkSentAt { get; set; }
}

/// <summary>
/// The platform roles (<c>.claude/rules/auth.md</c>, "Identity"). Each is assigned explicitly and none implies
/// another or any household membership. Seeded by the migration with fixed ids so every environment agrees.
/// </summary>
public static class PlatformRoles
{
    public const string Moderator = PlatformRoleNames.Moderator;
    public const string Editor = PlatformRoleNames.Editor;
    public const string TestKitchen = PlatformRoleNames.TestKitchen;
    public const string PlatformAdmin = PlatformRoleNames.PlatformAdmin;

    public static readonly IReadOnlyList<(Guid Id, string Name)> All =
    [
        (new Guid("0193a6c0-0000-7000-8000-000000000001"), Moderator),
        (new Guid("0193a6c0-0000-7000-8000-000000000002"), Editor),
        (new Guid("0193a6c0-0000-7000-8000-000000000003"), TestKitchen),
        (new Guid("0193a6c0-0000-7000-8000-000000000004"), PlatformAdmin),
    ];
}

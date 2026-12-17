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

    /// <summary>
    /// The version of the <c>analytics</c> purpose's wording this account last answered, or null while it has never
    /// answered (RP.0.11, PC-74). With <see cref="AnalyticsConsentGranted"/> it is the current answer, kept on the
    /// account so the gateway's session routes — which act as the gateway, not as the account — can read it without
    /// looking past the account query filter that guards what an account owns.
    /// </summary>
    /// <remarks>
    /// <c>identity.ConsentRecords</c> stays the record: these two columns are written in the same transaction as the
    /// decision that changed them, and the answer counts only while the version is the wording's current one, so
    /// raising it asks again here as everywhere else.
    /// </remarks>
    public int? AnalyticsConsentVersion { get; set; }

    /// <summary>The answer given to <see cref="AnalyticsConsentVersion"/>: yes, or no.</summary>
    public bool AnalyticsConsentGranted { get; set; }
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

    /// <summary>Writes editorial content (AD-01, RP.4.1).</summary>
    public const string Writer = PlatformRoleNames.Writer;

    /// <summary>Schedules, publishes and archives it (AD-01, RP.4.1).</summary>
    public const string Publisher = PlatformRoleNames.Publisher;

    /// <remarks>
    /// Appended to, never reordered: the ids are the seed data's and a row written under one stays under it. The
    /// editorial desk's two roles arrived with RP.4.1, which is the first prompt that had a workflow to separate.
    /// </remarks>
    public static readonly IReadOnlyList<(Guid Id, string Name)> All =
    [
        (new Guid("0193a6c0-0000-7000-8000-000000000001"), Moderator),
        (new Guid("0193a6c0-0000-7000-8000-000000000002"), Editor),
        (new Guid("0193a6c0-0000-7000-8000-000000000003"), TestKitchen),
        (new Guid("0193a6c0-0000-7000-8000-000000000004"), PlatformAdmin),
        (new Guid("0193a6c0-0000-7000-8000-000000000005"), Writer),
        (new Guid("0193a6c0-0000-7000-8000-000000000006"), Publisher),
    ];
}

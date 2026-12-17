namespace PantryCooks.BuildingBlocks.Auth;

/// <summary>
/// The platform roles' names, as the gateway's tokens carry them in <see cref="GatewayTokenDefaults.RoleClaim"/>
/// (<c>.claude/rules/auth.md</c>, "Identity"). Identity assigns them; every other service only reads them, so the names
/// live here rather than in Identity, which no other service may reference. Each is assigned explicitly and none
/// implies another.
/// </summary>
public static class PlatformRoleNames
{
    public const string Moderator = "Moderator";

    /// <summary>
    /// Writes editorial content (AD-01, RP.4.1). A writer drafts a piece and sends it for review; they cannot approve
    /// their own, and cannot touch anybody else's.
    /// </summary>
    public const string Writer = "Writer";

    public const string Editor = "Editor";
    public const string TestKitchen = "TestKitchen";

    /// <summary>
    /// Schedules, publishes and archives editorial content (AD-01, RP.4.1). A publisher decides when something goes
    /// out; they do not decide whether it is good enough, which is the editor's, and they do not write it.
    /// </summary>
    public const string Publisher = "Publisher";

    public const string PlatformAdmin = "PlatformAdmin";
}

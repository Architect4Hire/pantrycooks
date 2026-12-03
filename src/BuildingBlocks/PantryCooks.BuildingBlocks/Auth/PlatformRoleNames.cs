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
    public const string Editor = "Editor";
    public const string TestKitchen = "TestKitchen";
    public const string PlatformAdmin = "PlatformAdmin";
}

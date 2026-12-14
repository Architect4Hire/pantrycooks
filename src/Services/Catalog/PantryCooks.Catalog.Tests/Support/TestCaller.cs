using PantryCooks.BuildingBlocks.Auth;

namespace PantryCooks.Catalog.Tests.Support;

/// <summary>
/// Who the request is from, as the gateway's validated token would say it, set by the test. Catalog's public reads
/// are anonymous; its editors' routes are the <c>Editor</c> role's, and the admin audit log records which role
/// changed an ingredient (RP.3.1, PC-62), so a test driving those routes signs in with that role.
/// </summary>
public sealed class TestCaller : ICurrentCaller
{
    public string? AccountId { get; private set; }

    public string? ServiceName { get; private set; }

    public bool IsUser { get; private set; }

    public bool IsService { get; private set; }

    public bool HasAnalyticsConsent { get; private set; }

    public IReadOnlyList<string> PlatformRoles { get; private set; } = [];

    public void SignedIn(Guid accountId, params string[] roles) =>
        (IsUser, IsService, AccountId, ServiceName, PlatformRoles) = (true, false, accountId.ToString(), null, roles);

    public void Anonymous() =>
        (IsUser, IsService, AccountId, ServiceName, PlatformRoles) = (false, false, null, null, []);
}

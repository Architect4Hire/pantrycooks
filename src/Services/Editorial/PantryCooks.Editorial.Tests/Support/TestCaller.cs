using PantryCooks.BuildingBlocks.Auth;

namespace PantryCooks.Editorial.Tests.Support;

/// <summary>
/// Who the request is from, as the gateway's validated token would say it, set by the test. The desk's routes are the
/// four editorial roles', and the admin audit log records which role acted (RP.3.1), so a test driving those routes
/// signs in with the role whose move it is taking.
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

    /// <summary>A consumer, a job or a worker: the service itself, with nobody asking.</summary>
    public void AsService(string name) =>
        (IsUser, IsService, AccountId, ServiceName, PlatformRoles) = (false, true, null, name, []);

    public void Anonymous() =>
        (IsUser, IsService, AccountId, ServiceName, PlatformRoles) = (false, false, null, null, []);
}

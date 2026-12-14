using PantryCooks.BuildingBlocks.Auth;

namespace PantryCooks.Recipes.Tests.Support;

/// <summary>
/// Who the request is from, as the gateway's validated token would say it, set by the test. A recipe's author is read
/// from here and nowhere else (PC-134).
/// </summary>
public sealed class TestCaller : ICurrentCaller
{
    public string? AccountId { get; private set; }

    public string? ServiceName { get; private set; }

    public bool IsUser { get; private set; }

    public bool IsService { get; private set; }

    public bool HasAnalyticsConsent => false;

    /// <summary>
    /// The platform roles the gateway's token carries (RP.3.1). The admin audit log writes down which role an action
    /// was taken in, and refuses an action the caller's roles do not allow, so a test driving an editors' route signs
    /// in with the roles that route requires.
    /// </summary>
    public IReadOnlyList<string> PlatformRoles { get; private set; } = [];

    public void SignedIn(Guid accountId, params string[] roles) =>
        (IsUser, IsService, AccountId, ServiceName, PlatformRoles) = (true, false, accountId.ToString(), null, roles);

    public void Service(string name) =>
        (IsUser, IsService, AccountId, ServiceName, PlatformRoles) = (false, true, null, name, []);

    public void Anonymous() =>
        (IsUser, IsService, AccountId, ServiceName, PlatformRoles) = (false, false, null, null, []);
}

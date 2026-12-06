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

    public void SignedIn(Guid accountId) =>
        (IsUser, IsService, AccountId, ServiceName) = (true, false, accountId.ToString(), null);

    public void Service(string name) => (IsUser, IsService, AccountId, ServiceName) = (false, true, null, name);

    public void Anonymous() => (IsUser, IsService, AccountId, ServiceName) = (false, false, null, null);
}

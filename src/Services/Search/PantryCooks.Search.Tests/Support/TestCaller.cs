using PantryCooks.BuildingBlocks.Auth;

namespace PantryCooks.Search.Tests.Support;

/// <summary>
/// Who the request is from, as the gateway's validated token would say it, set by the test. Search's public reads
/// are anonymous; the home feed asks only whether there is an account at all, to decide whether its first row is
/// the visitor's own (RP.1.17, PC-204).
/// </summary>
public sealed class TestCaller : ICurrentCaller
{
    public string? AccountId { get; private set; }

    public string? ServiceName { get; private set; }

    public bool IsUser { get; private set; }

    public bool IsService { get; private set; }

    public bool HasAnalyticsConsent => false;

    /// <summary>The platform roles the token carries (RP.3.1); Search records no admin action.</summary>
    public IReadOnlyList<string> PlatformRoles => [];

    public void SignedIn(Guid accountId) =>
        (IsUser, IsService, AccountId, ServiceName) = (true, false, accountId.ToString(), null);

    public void Anonymous() => (IsUser, IsService, AccountId, ServiceName) = (false, false, null, null);
}

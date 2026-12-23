using PantryCooks.BuildingBlocks.Messages;

namespace PantryCooks.Identity.Contracts;

/// <summary>The Identity service's names, as the rest of the platform refers to it.</summary>
public static class IdentityService
{
    /// <summary>Its token audience, schema, topic prefix and Aspire resource prefix.</summary>
    public const string Name = "identity";

    /// <summary>
    /// The only caller its internal session routes accept: the gateway, which owns the browser session and mints its
    /// own service token for them (<c>.claude/rules/auth.md</c>, "Gateway-to-service trust").
    /// </summary>
    public const string SessionCaller = "gateway";
}

/// <summary>
/// The internal session API (<c>/api/v1/internal/sessions</c>): the gateway asks Identity whether a password is right
/// and whether a session is still good. Never routed from a browser; it takes only the gateway's service token.
/// </summary>
public static class IdentitySessionRoutes
{
    /// <summary><c>POST</c> a <see cref="VerifyCredentialsRequest"/>; a <see cref="SessionAccount"/> or a problem.</summary>
    public const string VerifyCredentials = "api/v1/internal/sessions";

    /// <summary><c>POST</c> a <see cref="ValidateSessionRequest"/>; a <see cref="SessionAccount"/> or a problem.</summary>
    public const string ValidateSession = "api/v1/internal/sessions/validate";
}

/// <summary>An email and password to check, exactly as the person typed them.</summary>
public sealed record VerifyCredentialsRequest(string? Email, string? Password);

/// <summary>A session's account and the security stamp it was signed in under.</summary>
public sealed record ValidateSessionRequest(Guid AccountId, string? SecurityStamp);

/// <summary>
/// What the gateway keeps in a session ticket: the account, the name to greet it by, its platform roles, the
/// security stamp a password change or reset rotates, which ends every session signed in under the old one, and
/// whether the account has consented to <c>analytics</c>. None of it reaches the browser.
/// </summary>
/// <param name="AnalyticsConsent">
/// The account's current answer to the <c>analytics</c> purpose (RP.0.8, PC-47), which the gateway stamps on the
/// user tokens it mints so a service can record a funnel event under the account (RP.0.11). Unset or denied is
/// <c>false</c>, and the default is <c>false</c>: a caller that does not say is a caller that did not consent.
/// </param>
public sealed record SessionAccount(
    Guid AccountId,
    string DisplayName,
    IReadOnlyList<string> Roles,
    string SecurityStamp,
    bool AnalyticsConsent = false);

/// <summary>
/// An account was created (RP.5.1). Household is its first subscriber: it gives the account its personal household
/// (<c>.claude/rules/tenancy.md</c>, "Resolution").
/// </summary>
/// <remarks>
/// It carries the opaque account id and an instant, and deliberately not the name: what a person is called inside a
/// household is a name they choose there. The address is not confirmed yet when this is published.
/// </remarks>
/// <param name="AccountId">The account that was created.</param>
/// <param name="RegisteredAt">When.</param>
[IntegrationEvent("Identity.AccountRegistered", 1)]
public sealed record AccountRegisteredV1(string AccountId, DateTimeOffset RegisteredAt)
    : IIntegrationEvent, IAccountMessage;

/// <summary>
/// An account asked to be deleted, and Identity has erased its own rows (RP.0.8, PC-53). Every service that holds
/// anything about an account erases it on this and publishes its own <c>&lt;Service&gt;.AccountDataErased.v1</c>;
/// Identity completes the deletion when every participating service has answered.
/// </summary>
/// <remarks>
/// It carries the opaque account id and nothing else: not the address, not the name, not a reason. A consumer that
/// needed more would be holding more than it should.
/// </remarks>
/// <param name="AccountId">The account that was erased.</param>
/// <param name="RequestedAt">When the person asked.</param>
[IntegrationEvent("Identity.AccountDeletionRequested", 1)]
public sealed record AccountDeletionRequestedV1(string AccountId, DateTimeOffset RequestedAt)
    : IIntegrationEvent, IAccountMessage;

/// <summary>The services Identity waits for before an account's deletion is complete (PC-53).</summary>
/// <remarks>
/// In code rather than configuration: a deployment that could shorten this list could mark a deletion complete while
/// a service still held the person's data. A service joins the workflow by adding itself here, in the same change
/// that gives it the handler and the answer (<c>.claude/rules/tenancy.md</c>, "Ownership across services").
/// </remarks>
public static class AccountDeletionParticipants
{
    /// <summary>Media (RP.1.1) holds the pictures an account uploaded.</summary>
    public const string Media = "media";

    /// <summary>
    /// Recipes (RP.1.2) holds its projection of those pictures — the uploader's description of each and the credit
    /// they asked for, both of which a recipe page serves (PC-101).
    /// </summary>
    public const string Recipes = "recipes";

    /// <summary>
    /// Catalog (RP.3.1) holds the actor of every admin action it recorded — who created, saved, merged, retired or
    /// reinstated an ingredient (AD-09, the record PC-62 left to that prompt). The catalogue itself is platform
    /// reference data and is nobody's.
    /// </summary>
    public const string Catalog = "catalog";

    /// <summary>
    /// Community (RP.3.2) holds who submitted each thing in the moderation queue and who decided about it — the
    /// first thing it has ever held about anyone (AD-02). The decisions themselves stay and lose the people in them.
    /// </summary>
    public const string Community = "community";

    /// <summary>
    /// The AI service (RP.3.3) holds an account's AI allowance, the periods it is spent over, the holds taken against
    /// them, the work that was asked for and the provenance of every provider call made for it (AI-09). Unlike every
    /// participant before it, <b>all</b> of what it holds is one account's own, so all of it is deleted rather than
    /// losing whom it names.
    /// </summary>
    public const string Ai = "ai";

    /// <summary>
    /// Editorial (AD-01, RP.4.1) holds who wrote each piece of editorial content and who took each recorded action on
    /// it. The pieces stay and lose their byline, exactly as a recipe does when its author leaves (PC-137): a
    /// published article is content the site keeps, and a draft deleted out from under an editor's review would be a
    /// URL that stopped working because somebody closed their account.
    /// </summary>
    public const string Editorial = "editorial";

    /// <summary>
    /// Commerce (GR-09, RP.4.6) holds who added, changed or turned off each affiliate link: the actor of its admin audit
    /// log, and nothing else about anyone. The actions stay and lose the person.
    /// </summary>
    public const string Commerce = "commerce";

    /// <summary>
    /// Household (AC-02, RP.5.1) holds the account's personal household, its place in every shared one with the name it
    /// is known by there, and the invitations it sent. All of that goes; a shared household stays for the others, and
    /// passes to its longest-standing member when the account that is going owned it.
    /// </summary>
    public const string Household = "household";

    /// <summary>Every service that must answer, lower case, as its <c>AccountDataErased</c> names it.</summary>
    public static IReadOnlyList<string> All { get; } = [Media, Recipes, Catalog, Community, Ai, Editorial, Commerce, Household];
}

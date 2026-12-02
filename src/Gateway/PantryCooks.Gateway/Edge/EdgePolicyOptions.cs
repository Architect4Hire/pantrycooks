using System.ComponentModel.DataAnnotations;

namespace PantryCooks.Gateway.Edge;

/// <summary>
/// The edge's own numbers (<c>.claude/rules/gateway.md</c>, "Edge policy"). Configuration, never literals in a
/// pipeline. RP.13.2 (NF-08) owns the real rate-limit shape — per-route policies, a trusted-proxy aware client
/// partition and the anonymous-read policy's own numbers; these are the conservative baseline until then.
/// </summary>
public sealed class EdgePolicyOptions
{
    public const string SectionName = "Edge";

    /// <summary>Requests one client may send in <see cref="RateLimitWindowSeconds"/> before being refused.</summary>
    [Range(1, 100_000)]
    public int RateLimitPermitsPerWindow { get; init; } = 300;

    [Range(1, 3600)]
    public int RateLimitWindowSeconds { get; init; } = 60;

    /// <summary>Requests held while a client is at its limit, rather than refused outright.</summary>
    [Range(0, 1_000)]
    public int RateLimitQueueLimit { get; init; }

    /// <summary>Sign-in attempts one address may make in a minute (<see cref="EdgePolicy.SignInPolicy"/>).</summary>
    [Range(1, 1_000)]
    public int SignInPermitsPerMinute { get; init; } = 10;

    /// <summary>Requests to Identity's account routes one address may make in a minute (<see cref="EdgePolicy.AccountPolicy"/>).</summary>
    [Range(1, 1_000)]
    public int AccountPermitsPerMinute { get; init; } = 30;

    /// <summary>
    /// Requests to a signed-in account's own data one address may make in a minute
    /// (<see cref="EdgePolicy.AccountDataPolicy"/>). Higher than the anonymous routes', because a page here reads
    /// and saves repeatedly and several people may share one address.
    /// </summary>
    [Range(1, 1_000)]
    public int AccountDataPermitsPerMinute { get; init; } = 60;

    /// <summary>
    /// Export requests and downloads one address may make in a minute
    /// (<see cref="EdgePolicy.AccountExportPolicy"/>). Lower than the rest, because each download builds an
    /// archive of the account's rows; a person downloads their data once, not repeatedly.
    /// </summary>
    [Range(1, 1_000)]
    public int AccountExportPermitsPerMinute { get; init; } = 10;
}

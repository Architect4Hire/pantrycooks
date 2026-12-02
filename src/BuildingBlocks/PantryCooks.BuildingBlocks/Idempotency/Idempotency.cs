using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;

namespace PantryCooks.BuildingBlocks.Idempotency;

/// <summary>
/// Retryable commands — send to cart, build a list from a plan, submit, purchase — accept an
/// <c>Idempotency-Key</c> (<c>.claude/rules/api-contract.md</c>, "Resource conventions"). The limits and stable
/// error codes of that contract.
/// </summary>
public static class IdempotencyPolicy
{
    /// <summary>How long a completed key replays its result before the same key may run afresh.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromHours(24);

    public const int KeyMaxLength = 255;
    public const int OperationMaxLength = 100;
    public const int AccountIdMaxLength = 128;

    /// <summary>The header a client sends, and the header set on a replayed response.</summary>
    public const string KeyHeader = "Idempotency-Key";
    public const string ReplayedHeader = "Idempotent-Replayed";

    public const string KeyRequiredCode = "idempotency.key_required";
    public const string KeyInvalidCode = "idempotency.key_invalid";

    /// <summary>The key was already used for a different request: a 422 (<see cref="ProblemResults.StatusFor"/>).</summary>
    public const string KeyReusedCode = ProblemResults.IdempotencyKeyReusedCode;

    /// <summary>The household scope stored for a command that is not about a household (an account command).</summary>
    public static readonly Guid NoHousehold = Guid.Empty;
}

/// <summary>The server secret keying the request fingerprint (section <c>Idempotency</c>).</summary>
public sealed class IdempotencyOptions
{
    public const string SectionName = "Idempotency";

    /// <summary>Base64, at least 32 bytes: the AppHost's <c>idempotency-fingerprint-key</c>. A secret.</summary>
    public string FingerprintKey { get; set; } = string.Empty;

    public static bool IsValidKey(string value)
    {
        try
        {
            return Convert.FromBase64String(value).Length >= 32;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

/// <summary>A command a facade has declared idempotent.</summary>
/// <param name="AccountId">The authenticated caller (<c>ICurrentCaller</c>). Never taken from request input.</param>
/// <param name="HouseholdId">The resolved household, or null for an account command.</param>
/// <param name="Operation">A stable operation name, e.g. <c>lists.build_from_plan</c>.</param>
/// <param name="Key">The client's <c>Idempotency-Key</c>, if it sent one.</param>
/// <param name="Fingerprint">
/// What makes two requests "the same": the operation's meaningful inputs. HMAC-hashed and never stored; still, it
/// never includes a secret.
/// </param>
/// <param name="KeyRequired">When false, a request without a key simply runs once, unprotected.</param>
public sealed record IdempotentCommand(
    string AccountId, Guid? HouseholdId, string Operation, string? Key, object Fingerprint, bool KeyRequired = true);

/// <summary>The result, and whether it was replayed from an earlier committed request.</summary>
public sealed record IdempotentOutcome<T>(OperationResult<T> Result, bool Replayed);

/// <summary>
/// Runs a facade's command at most once per key. A facade opts in per operation and wraps its single Business
/// call; the operation writes only through the service's own <c>DbContext</c>, so its writes, its outbox rows and
/// the idempotency record commit together or not at all.
/// </summary>
/// <remarks>
/// A replay answers with the stored result <b>without running the operation</b>, so nothing inside the operation
/// re-checks access. The facade authorizes — membership, role, ownership — <b>before</b> calling this, on every
/// request, so a member removed since the first request is refused rather than replayed.
/// </remarks>
public interface IIdempotentCommandExecutor
{
    Task<IdempotentOutcome<T>> ExecuteAsync<T>(
        IdempotentCommand command,
        Func<CancellationToken, Task<OperationResult<T>>> operation,
        CancellationToken cancellationToken);
}

public static class IdempotencyHttp
{
    /// <summary>
    /// A replay answers with the original success plus <c>Idempotent-Replayed: true</c>; a failure is a problem
    /// (a reused key with a different payload is 422).
    /// </summary>
    public static IActionResult IdempotentResult<T>(
        this ControllerBase controller, IdempotentOutcome<T> outcome, Func<T, IActionResult> onSuccess)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(outcome);

        if (outcome.Replayed)
        {
            controller.Response.Headers[IdempotencyPolicy.ReplayedHeader] = "true";
        }

        return outcome.Result.Succeeded ? onSuccess(outcome.Result.Value) : controller.ProblemFor(outcome.Result.Error);
    }
}

using PantryCooks.BuildingBlocks.Problems;

namespace PantryCooks.Ai.Domain.Managers;

/// <summary>
/// The AI service's stable error codes (<c>.claude/rules/api-contract.md</c>): what a caller reads beside a
/// <c>ProblemDetails</c>, and what a test asserts on.
/// </summary>
public static class AiErrorCodes
{
    /// <summary>The account's allowance for this period is spent, so no hold could be taken.</summary>
    /// <remarks>
    /// A <c>429</c> carrying the caller's own figures only: what is exhausted and when it resets
    /// (<c>.claude/rules/backend.md</c>, "Limits"). It never says what anybody else has spent.
    /// </remarks>
    public const string AllowanceExhausted = "ai.allowance.exhausted";

    /// <summary>AI is switched off for this account, whatever allowance remains.</summary>
    /// <remarks>
    /// Deliberately not an <c>.exhausted</c>: a spent allowance says when it resets and this has no reset time to
    /// offer, so folding them together would make one of the two answers a lie.
    /// </remarks>
    public const string AllowanceSuspended = "ai.allowance.suspended";

    /// <summary>
    /// Two runs reached for one period at once and this one lost after every retry. Nothing was written and nothing
    /// about the record changed, so the same request is the fix — which is why it is <c>Same</c> rather than
    /// <c>Reread</c>.
    /// </summary>
    [RetryAdvice(ProblemRetry.Same)]
    public const string AllowanceConflict = "ai.allowance.conflict";

    /// <summary>This deployment does not offer the kind of work that was asked for.</summary>
    public const string TaskKindUnknown = "ai.task.kind_unknown";

    /// <summary>No task of that id belongs to this account.</summary>
    public const string TaskNotFound = "ai.task.not_found";
}

using System.ClientModel;
using PantryCooks.Ai.Domain.Gateways;
using PantryCooks.Ai.Domain.Managers.Output;

namespace PantryCooks.Ai.Provider;

/// <summary>
/// Reads the provider SDK's own exception, which carries the status code and the content-filter reason the domain's
/// fallback cannot see.
/// </summary>
/// <remarks>
/// <para>
/// <b>This class is why a safety block is never retried.</b> With the domain's fallback alone, a rate limit, a
/// content filter and a dropped connection all arrive as "some provider exception" and are all treated as transient —
/// and a retried safety block is the one thing <c>.claude/rules/ai.md</c> names specifically. The SDK's status code
/// is what tells them apart, and only this assembly may name the type that carries it.
/// </para>
/// <para>
/// Nothing of the provider's body is kept. The summary is this class's own words, because a provider's message can
/// quote the prompt that caused it, and a problem body never carries provider text
/// (<c>.claude/rules/api-contract.md</c>, "Shapes").
/// </para>
/// </remarks>
public sealed class OpenAiFailureClassifier : DefaultAiFailureClassifier
{
    public override AiFailureClassification Classify(Exception exception, CancellationToken callerToken)
    {
        ArgumentNullException.ThrowIfNull(exception);

        return exception is ClientResultException result
            ? FromStatus(result)
            : base.Classify(exception, callerToken);
    }

    private static AiFailureClassification FromStatus(ClientResultException result) => result.Status switch
    {
        // A content filter. Not transient, and never retried: asking the same thing again gets the same refusal, and
        // spending a cook's allowance discovering that is the failure the rule exists to prevent.
        400 when MentionsContentFilter(result) => new(
            AiFailureCategory.SafetyBlocked,
            false,
            null,
            "The provider's safety filter refused the request or the answer."),

        429 => new(AiFailureCategory.RateLimited, true, RetryAfter(result), "The provider rate-limited the request."),

        408 or 504 => new(AiFailureCategory.Timeout, true, null, "The provider timed out."),

        402 => new(AiFailureCategory.Quota, false, null, "The provider reports no remaining quota."),

        401 or 403 => new(AiFailureCategory.Provider, false, null, "The provider rejected the credentials."),

        >= 500 => new(AiFailureCategory.Provider, true, null, "The provider returned a server error."),

        >= 400 => new(
            AiFailureCategory.Provider, false, null, $"The provider rejected the request ({result.Status})."),

        _ => new(AiFailureCategory.Provider, true, null, "The provider could not be reached."),
    };

    /// <summary>
    /// Whether a 400 is a content filter rather than a malformed request.
    /// </summary>
    /// <remarks>
    /// Read from the exception's own message, which is the only place the SDK surfaces the code without parsing the
    /// body. Matched on the provider's stable code strings, not on prose; the message itself is never stored or
    /// logged, only tested.
    /// </remarks>
    private static bool MentionsContentFilter(ClientResultException result) =>
        result.Message.Contains("content_filter", StringComparison.OrdinalIgnoreCase)
        || result.Message.Contains("ResponsibleAIPolicyViolation", StringComparison.OrdinalIgnoreCase)
        || result.Message.Contains("content_policy_violation", StringComparison.OrdinalIgnoreCase);

    /// <summary>The delay the provider asked for, when it said one.</summary>
    private static TimeSpan? RetryAfter(ClientResultException result) =>
        result.GetRawResponse()?.Headers.TryGetValue("retry-after", out var value) == true
            && int.TryParse(value, out var seconds)
                ? TimeSpan.FromSeconds(seconds)
                : null;
}

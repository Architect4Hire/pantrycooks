namespace PantryCooks.Ai.Domain.Managers.Output;

/// <summary>
/// Why a task failed, in terms stable enough to route on (<c>.claude/rules/ai.md</c>).
/// </summary>
/// <remarks>
/// <para>
/// The distinction that matters is retryable versus not. A provider timeout is worth another attempt; output that
/// failed its schema, a domain rule or a safety check is not, and retrying it blindly spends a cook's allowance
/// arriving at the same answer.
/// </para>
/// <para>
/// What this may not do is fold two causes into one member because they happened to be handled the same way on the
/// day — a category nobody can route on has stopped being a category.
/// </para>
/// </remarks>
public enum AiFailureCategory
{
    /// <summary>Not declared. Never valid on a stored row.</summary>
    Unspecified = 0,

    /// <summary>The request was refused before any provider call — a malformed or impossible ask.</summary>
    Validation = 1,

    /// <summary>The account's AI allowance is spent, so no hold could be taken.</summary>
    Quota = 2,

    /// <summary>The prompt template could not be resolved, so nothing could be sent.</summary>
    TemplateUnavailable = 3,

    /// <summary>The provider errored or was unreachable. Usually worth another attempt.</summary>
    Provider = 4,

    /// <summary>The provider refused for rate limiting. Retryable, after its stated delay.</summary>
    RateLimited = 5,

    /// <summary>The provider did not answer in time.</summary>
    Timeout = 6,

    /// <summary>The output did not satisfy its declared schema, and guessing at a repair is not allowed.</summary>
    OutputSchemaInvalid = 7,

    /// <summary>The output parsed but broke a domain rule.</summary>
    DomainInvalid = 8,

    /// <summary>
    /// The provider or a guardrail blocked the content: a safety filter, or an answer carrying an assurance
    /// PantryCooks cannot support (AI-09). Never retried blindly.
    /// </summary>
    SafetyBlocked = 9,

    /// <summary>The caller cancelled it. A failure of the task, not of anything else.</summary>
    Cancelled = 10,

    /// <summary>
    /// Claimed and abandoned more times than the attempt bound allows — a worker died mid-flight on every attempt.
    /// </summary>
    /// <remarks>
    /// Its own member rather than <see cref="Provider"/>, because the two ask for opposite responses: a provider
    /// outage resolves itself and this does not. Folding them together would make the metric that would tell an
    /// operator their workers are crashlooping read as "the provider is flaky".
    /// </remarks>
    LeaseAbandoned = 11,

    /// <summary>The deployment has no model configured, so the call could never have been made.</summary>
    NotConfigured = 12,
}

/// <summary>
/// Stable reason codes for a rejected model answer. Narrower than <see cref="AiFailureCategory"/>, which is what gets
/// recorded; these are what gets routed on.
/// </summary>
/// <remarks>
/// Every code is a string constant rather than an enum member so it can be logged, compared and asserted without a
/// mapping table, exactly as the application's other stable error codes are.
/// </remarks>
public static class AiOutputReason
{
    public const string EmptyPayload = "ai.output.empty_payload";

    /// <summary>
    /// The provider stopped the answer at the output ceiling. Whatever came back is the front of an answer, so it is
    /// a schema failure and gets the one correction — never parsed as though it were the whole thing.
    /// </summary>
    public const string Truncated = "ai.output.truncated";

    public const string PayloadTooLarge = "ai.output.payload_too_large";
    public const string MalformedJson = "ai.output.malformed_json";
    public const string SchemaVersionMissing = "ai.output.schema_version_missing";
    public const string SchemaVersionMismatch = "ai.output.schema_version_mismatch";
    public const string UnknownField = "ai.output.unknown_field";
    public const string ShapeInvalid = "ai.output.shape_invalid";
    public const string ValueTooLong = "ai.output.value_too_long";
    public const string IllegalCharacters = "ai.output.illegal_characters";
    public const string DomainInvalid = "ai.output.domain_invalid";

    /// <summary>
    /// The answer assures safety, absence or suitability — the one thing no PantryCooks output may say (AI-09,
    /// <c>.claude/rules/recipes.md</c>). Correctable: the model can state the same consequence without the assurance.
    /// </summary>
    public const string UnsupportedSafetyAssurance = "ai.output.unsupported_safety_assurance";

    /// <summary>
    /// The answer dropped a safety warning the source carried, so an adapted recipe would be shown with less caution
    /// than the one it came from (AI-09). Correctable, and never repaired on the model's behalf.
    /// </summary>
    public const string SafetyWarningDropped = "ai.output.safety_warning_dropped";
}

/// <summary>Why one model answer was rejected, in terms safe to store and to route on.</summary>
/// <param name="Category">What gets recorded on the task and the call record.</param>
/// <param name="ReasonCode">One of <see cref="AiOutputReason"/>.</param>
/// <param name="Message">
/// A sanitized explanation. Never the payload, a fragment of it, or any value from it, beyond the short quoted phrase
/// a claim refusal names so a reviewer can see which words were refused.
/// </param>
/// <param name="IsCorrectableByReprompt">
/// Whether asking the provider again, with the failure described, could plausibly produce a valid answer. The
/// validator reports it; the gateway decides whether to spend the one correction on it.
/// </param>
public sealed record AiOutputFailure(
    AiFailureCategory Category,
    string ReasonCode,
    string Message,
    bool IsCorrectableByReprompt)
{
    /// <summary>
    /// The most characters a stored failure summary may be, matching the column every service writes it to.
    /// </summary>
    /// <remarks>
    /// Stated here rather than only on the entity, because the value is produced in this file and persisted three
    /// files away. A refusal that cannot be saved rolls back the run that produced it — which is how the guardrail
    /// that refused an unsafe answer became the thing that lost the whole task.
    /// </remarks>
    public const int StoredSummaryMaxLength = 400;

    /// <summary>
    /// What a failure is <b>recorded</b> as, as against what the model is told.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Two different audiences, and they were one field until the architecture review found what that costs.
    /// <see cref="Message"/> is the correction a model is sent: it may be a paragraph, because it has to say what was
    /// wrong and what to do instead, and it is never stored. This is the sentence that goes in a column, and it is
    /// bounded to <see cref="StoredSummaryMaxLength"/> whatever the message says.
    /// </para>
    /// <para>
    /// It also carries no fragment of the model's answer. A claim refusal quotes the phrase it matched <em>to the
    /// model</em>, where it is the whole point of the correction; storing that phrase would put model output in two
    /// tables and contradict PC-271, so the stored summary names the reason and not the words.
    /// </para>
    /// </remarks>
    public string StoredSummary { get; init; } = Bounded(Message);

    /// <summary>
    /// Cuts a summary to the column, saying that it was cut. Null stays null: no failure is not an empty failure.
    /// </summary>
    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(summary))]
    public static string? Bounded(string? summary) =>
        summary is null || summary.Length <= StoredSummaryMaxLength
            ? summary
            : string.Concat(summary.AsSpan(0, StoredSummaryMaxLength - 1), "…");
}

/// <summary>A validated model answer of a capability's own document type, or the reason there isn't one.</summary>
/// <remarks>
/// The raw payload appears on neither path. A caller that receives a failure gets a reason code and a sanitized
/// message and cannot reach the JSON through this type at all — which is what "raw model output never reaches
/// Business or persistence" has to mean in practice.
/// </remarks>
public sealed class AiOutputValidationOutcome<TDocument>
    where TDocument : class
{
    private AiOutputValidationOutcome(TDocument? document, AiOutputFailure? failure) =>
        (Document, Failure) = (document, failure);

    public TDocument? Document { get; }

    public AiOutputFailure? Failure { get; }

    public bool Succeeded => Failure is null;

    public static AiOutputValidationOutcome<TDocument> Success(TDocument document) => new(document, null);

    public static AiOutputValidationOutcome<TDocument> Failed(AiOutputFailure failure) => new(null, failure);
}

/// <summary>Validates a provider's raw payload into one capability's own document type.</summary>
/// <remarks>
/// <para>
/// The seam the gateway calls instead of hard-coding one validator. RP.3.3 ships no document type, because it ships
/// no capability: the first capability defines its own triad — document, exported schema, validator — and passes the
/// validator here. The gateway's own job (timing, retrying, recording attempts, holding the ceiling) does not change
/// either way.
/// </para>
/// <para>
/// <b>Nothing is ever repaired.</b> A truncated or mis-shaped answer fails; it is never patched into something the
/// cook never reviewed and the model never said. An <em>empty</em> answer may be valid — "nothing needs changing" is
/// a result — and that is the capability's judgement, not this seam's.
/// </para>
/// </remarks>
/// <param name="payload">The provider's raw text.</param>
/// <param name="expectedSchemaVersion">The version the template declared, which the answer must match exactly.</param>
public delegate AiOutputValidationOutcome<TDocument> AiOutputValidatorDelegate<TDocument>(
    string? payload, string expectedSchemaVersion)
    where TDocument : class;

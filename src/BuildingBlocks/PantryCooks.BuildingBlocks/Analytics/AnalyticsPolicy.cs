using System.Text.RegularExpressions;

namespace PantryCooks.BuildingBlocks.Analytics;

/// <summary>
/// The limits of the funnel's events and of what one row may hold (RP.0.11). Shared by the catalogue, the recorder
/// and the table, so a stored row can never be larger or looser than what is declared here.
/// </summary>
public static partial class AnalyticsPolicy
{
    public const int EventNameMaxLength = 64;
    public const int ServiceNameMaxLength = 64;
    /// <summary>A W3C span id is sixteen hex characters; the column leaves room for a longer one.</summary>
    public const int SpanIdMaxLength = 32;

    /// <summary>The longest a <see cref="AnalyticsFieldKind.Token"/> value may be.</summary>
    public const int TokenMaxLength = 40;

    /// <summary>The whole JSON of one event's fields. A row that would exceed it is a defect, not a truncation.</summary>
    public const int FieldsMaxLength = 1024;

    public const int DefaultMaxCount = 1_000_000;
    public const int MaxTerms = 50;
    public const int MaxFilters = 50;
    public const int MaxLines = 10_000;
    public const int MaxSteps = 500;
    public const int MaxServings = 1_000;

    /// <summary>How many kinds of AI help one ask may cover (RP.3.6): tags, line readings and a nutrition estimate.</summary>
    public const int MaxAssistKinds = 3;
    public const int MaxRating = 5;

    /// <summary>How many photographs one check-in shows (CM-04, RP.3.8: <c>MadeItBounds.MaxPhotos</c>).</summary>
    public const int MaxPhotos = 4;

    /// <summary>Thirty days: longer than any cooking session, and a bound a wrong clock cannot pass.</summary>
    public const int MaxDurationSeconds = 30 * 24 * 60 * 60;

    /// <summary>How many buckets an experiment's weights are spread over.</summary>
    public const int ExperimentBuckets = 10_000;

    /// <summary>
    /// What a <see cref="AnalyticsFieldKind.Token"/> value, an experiment key and a variant name may look like:
    /// lower-case letters, digits and hyphens, starting with a letter. A sentence is not one.
    /// </summary>
    public static bool IsToken(string? value) =>
        value is { Length: > 0 and <= TokenMaxLength } && TokenPattern().IsMatch(value);

    [GeneratedRegex("^[a-z][a-z0-9-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex TokenPattern();
}

/// <summary>
/// An event, or a field of one, that the catalogue does not declare (RP.0.11). A programming error at the call
/// site, not a runtime condition: it is thrown, and <c>AnalyticsContractTests</c> proves each refusal. The runtime
/// condition — more events than the buffer holds — drops rows and counts them instead.
/// </summary>
public sealed class AnalyticsContractException(string message) : InvalidOperationException(message);

using PantryCooks.BuildingBlocks.Messages;

namespace PantryCooks.Ai.Contracts;

/// <summary>
/// The reasons a moderation score may name (AI-07, RP.3.4): a closed list the model picks from and nothing else.
/// </summary>
/// <remarks>
/// <para>
/// A closed list rather than free text, for the reason every analytics field is one of six kinds
/// (<c>.claude/rules/analytics.md</c>): a reason a moderator can filter and count is worth more than a sentence
/// nobody can group, and free text from a model is text PantryCooks would then have to moderate.
/// </para>
/// <para>
/// These describe <b>what the text is</b>, never what the food is. Nothing here says anything about an allergen, a
/// diet or food safety: the score has no field for those, and the prompt says so
/// (<c>.claude/rules/ai.md</c>, "Deterministic work stays deterministic").
/// </para>
/// </remarks>
public static class ModerationScoreFlags
{
    /// <summary>It is selling something: a link, a discount code, a shop.</summary>
    public const string PromotionalLink = "promotional-link";

    /// <summary>It carries an address, a telephone number or a handle to contact someone off the platform.</summary>
    public const string ContactDetails = "contact-details";

    /// <summary>It is not words a cook wrote: keyboard mashing, a repeated string, machine filler.</summary>
    public const string NonsenseText = "nonsense-text";

    /// <summary>It attacks or demeans a person or a group.</summary>
    public const string AbusiveLanguage = "abusive-language";

    /// <summary>It is sexual content.</summary>
    public const string SexualContent = "sexual-content";

    /// <summary>It has nothing to do with cooking.</summary>
    public const string OffTopic = "off-topic";

    /// <summary>Every flag a score may carry. One the model invents is refused with the whole answer.</summary>
    public static IReadOnlyList<string> All { get; } =
        [PromotionalLink, ContactDetails, NonsenseText, AbusiveLanguage, SexualContent, OffTopic];

    /// <summary>The most flags one score may carry, so a model cannot answer with the whole list.</summary>
    public const int MaxPerScore = 4;

    /// <summary>The highest either score may be; the lowest is 0.</summary>
    public const int MaxScore = 100;

    /// <summary>The most characters the moderator's note may be.</summary>
    public const int MaxNoteLength = 200;
}

/// <summary>
/// A model has read one thing waiting in the moderation queue and scored it (AI-07, RP.3.4). Community stores it on
/// the item, orders the queue by it and shows it to a moderator under a generated label.
/// </summary>
/// <remarks>
/// <para>
/// <b>It decides nothing.</b> The item is still waiting when this arrives, and the only thing that moves it is a
/// moderator's decision (<c>.claude/rules/community.md</c>, "Moderation": AI pre-scoring orders and flags the queue;
/// it never publishes or removes anything). A consumer that acted on this would be the one failure AI-07 exists to
/// prevent.
/// </para>
/// <para>
/// The capability's own result, beside the lifecycle's <see cref="AiTaskCompletedV1"/> rather than instead of it: the
/// lifecycle event says the work finished, and this says what the work found. Both are written to the AI service's
/// outbox in the run's own transaction, so a score is published only for a run that committed. This is the first
/// capability, and therefore the first answer to the question RP.3.3 left open — how a capability's result travels
/// (PC-270).
/// </para>
/// <para>
/// No account travels on it. The run is platform work paid for by a configured platform allowance, not by the author
/// of the thing being judged, so an account id here would name nobody; and who wrote the item is Community's own
/// knowledge already (<c>.claude/rules/messaging.md</c>, "Envelope": ids and the facts consumers need).
/// </para>
/// </remarks>
/// <param name="TaskId">The task Community asked for, which is how it matches the answer to the item it asked about.</param>
/// <param name="ItemId">The queued item that was read, as Community named it.</param>
/// <param name="Spam">How much of a sales pitch the text reads as, 0 to 100.</param>
/// <param name="Toxicity">How abusive the text reads as, 0 to 100.</param>
/// <param name="Flags">The reasons, from <see cref="ModerationScoreFlags"/>; empty when the model named none.</param>
/// <param name="Note">One sentence for the moderator, or null. Model prose, shown under a generated label.</param>
/// <param name="ModelName">What answered, for the provenance line beneath that label.</param>
/// <param name="PromptTemplateId">The template it answered from.</param>
/// <param name="PromptTemplateVersion">That template's version.</param>
/// <param name="ScoredAt">When the answer was accepted.</param>
[IntegrationEvent("Ai.ModerationScored", 1)]
public sealed record ModerationScoredV1(
    Guid TaskId,
    Guid ItemId,
    int Spam,
    int Toxicity,
    IReadOnlyList<string> Flags,
    string? Note,
    string ModelName,
    string PromptTemplateId,
    string PromptTemplateVersion,
    DateTimeOffset ScoredAt) : IIntegrationEvent;

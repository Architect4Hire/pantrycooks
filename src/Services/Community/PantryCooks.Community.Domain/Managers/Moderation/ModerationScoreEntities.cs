using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace PantryCooks.Community.Domain.Managers.Moderation;

/// <summary>
/// Where one item's AI score is (AI-07, RP.3.4). A state rather than a nullable number, because "nobody has scored
/// this yet" and "a model read it and found nothing wrong" are opposite facts and a bare 0 cannot tell them apart.
/// </summary>
public static class ModerationScoreStates
{
    /// <summary>Scoring is off in this deployment, so none was ever asked for.</summary>
    public const string NotRequested = "not-requested";

    /// <summary>Asked for; the answer has not arrived. The item is waiting for a moderator either way.</summary>
    public const string Pending = "pending";

    /// <summary>A model read it and answered.</summary>
    public const string Scored = "scored";

    /// <summary>
    /// The AI service could not answer — no model configured, the allowance spent, the provider down. The moderator
    /// is told so, rather than being shown an absence that reads like a clean score.
    /// </summary>
    public const string Unavailable = "unavailable";

    public static IReadOnlyList<string> All { get; } = [NotRequested, Pending, Scored, Unavailable];
}

/// <summary>
/// What a model found in one queued item's title (AI-07, RP.3.4): a reading of the item, kept beside it and never
/// part of it.
/// </summary>
/// <remarks>
/// <para>
/// <b>It decides nothing.</b> An item with a score of 100 for spam is still <c>pending</c> until a moderator says
/// otherwise; nothing in this table is read by any code that changes an item's state
/// (<c>.claude/rules/community.md</c>, "Moderation": AI pre-scoring orders and flags the queue, and a person makes
/// every decision).
/// </para>
/// <para>
/// Its own table rather than eleven more columns on the item, because the item is what was submitted and this is
/// what a model thought of it — two things a moderator reads differently, and only one of which carries a generated
/// label. The provenance is here for the same reason: the label's words and its line are the server's, and a page
/// invents neither (<c>.claude/rules/ai.md</c>, "Output lifecycle and labeling").
/// </para>
/// <para>
/// It holds nothing about a person, so an account's deletion leaves it alone. <see cref="Note"/> is model prose
/// about a title, not about its author.
/// </para>
/// </remarks>
internal sealed class ModerationScore
{
    /// <summary>The item this is a reading of, and the row's key: one score per item, ever.</summary>
    public Guid ItemId { get; set; }

    /// <summary>One of <see cref="ModerationScoreStates"/>.</summary>
    public required string State { get; set; }

    /// <summary>
    /// The AI task Community asked for, which is how an answer is matched to the item it was asked about.
    /// </summary>
    /// <remarks>
    /// Chosen by Community, because the asking service chooses a task's id so that a redelivery and a retry name the
    /// same task (<c>Ai.RunAiTask</c>). An answer naming a task this row does not expect is ignored: the item has been
    /// asked about again since, and an older reading must not overwrite a newer one.
    /// </remarks>
    public Guid? TaskId { get; set; }

    /// <summary>When the work was asked for, or null when none was.</summary>
    public DateTimeOffset? RequestedAt { get; set; }

    /// <summary>How much of a sales pitch the text reads as, 0 to 100, or null until it is scored.</summary>
    public int? Spam { get; set; }

    /// <summary>How abusive the text reads as, 0 to 100, or null until it is scored.</summary>
    public int? Toxicity { get; set; }

    /// <summary>
    /// The one figure the queue is ordered by: the greater of the two.
    /// </summary>
    /// <remarks>
    /// Worked out here, on the server, and stored — not divided or compared by a page. Two surfaces that each decided
    /// which score mattered would disagree about which item is worst, and the browser does no domain arithmetic
    /// (<c>.claude/rules/frontend.md</c>).
    /// </remarks>
    public int? RiskScore { get; set; }

    /// <summary>One sentence for the moderator, or null. Model prose, shown under a generated label.</summary>
    public string? Note { get; set; }

    /// <summary>The stable <c>ai.*</c> code, when the AI service answered that it could not do the work.</summary>
    public string? FailureReason { get; set; }

    /// <summary>What answered, for the provenance line under the label.</summary>
    public string? ModelName { get; set; }

    /// <summary>The template it answered from.</summary>
    public string? PromptTemplateId { get; set; }

    /// <summary>That template's version.</summary>
    public string? PromptTemplateVersion { get; set; }

    /// <summary>When the answer was accepted, or null.</summary>
    public DateTimeOffset? ScoredAt { get; set; }

    /// <summary>Moved by every write.</summary>
    public int Version { get; set; }

    /// <summary>The reasons the model named, from <c>ModerationScoreFlags</c>.</summary>
    public ICollection<ModerationScoreFlagRow> Flags { get; } = [];
}

/// <summary>One reason a score named, from the closed list in <c>Ai.Contracts</c>.</summary>
/// <remarks>
/// Rows rather than a joined string, so a moderator can filter the queue by a reason and an operator can count them.
/// A flag outside the published list never reaches here: the AI service refuses the whole answer that carried it.
/// </remarks>
internal sealed class ModerationScoreFlagRow
{
    public Guid ItemId { get; set; }

    /// <summary>One of <c>ModerationScoreFlags</c>.</summary>
    public required string Flag { get; set; }
}

internal sealed class ModerationScoreConfiguration : IEntityTypeConfiguration<ModerationScore>
{
    public void Configure(EntityTypeBuilder<ModerationScore> builder)
    {
        builder.ToTable("ModerationScores");

        // The item is the key: one reading per item, which the database guarantees rather than the code above it.
        builder.HasKey(score => score.ItemId);
        builder.Property(score => score.ItemId).ValueGeneratedNever();

        builder.Property(score => score.State).IsRequired().HasMaxLength(ModerationLengths.Code);
        builder.Property(score => score.FailureReason).HasMaxLength(ModerationLengths.Code);
        builder.Property(score => score.ModelName).HasMaxLength(ModerationLengths.ModelName);
        builder.Property(score => score.PromptTemplateId).HasMaxLength(ModerationLengths.ModelName);
        builder.Property(score => score.PromptTemplateVersion).HasMaxLength(ModerationLengths.Code);
        builder.Property(score => score.Note).HasMaxLength(ModerationLengths.ScoreNote);
        builder.Property(score => score.Version).IsConcurrencyToken();

        // An answer arrives naming the task it was asked for, and is matched by it.
        builder.HasIndex(score => score.TaskId).HasDatabaseName("IX_ModerationScores_Task");

        // What the risk-ordered page reads. Not index-covered on its own — the page's state filter is on the item —
        // which is an acceptable join at a queue's size and the first thing to denormalise if it ever is not.
        builder.HasIndex(score => score.RiskScore).HasDatabaseName("IX_ModerationScores_Risk");

        builder.HasMany(score => score.Flags).WithOne()
            .HasForeignKey(flag => flag.ItemId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ModerationScoreFlagConfiguration : IEntityTypeConfiguration<ModerationScoreFlagRow>
{
    public void Configure(EntityTypeBuilder<ModerationScoreFlagRow> builder)
    {
        builder.ToTable("ModerationScoreFlags");

        // One flag once per item: a model that named the same reason twice cannot write it twice.
        builder.HasKey(flag => new { flag.ItemId, flag.Flag });
        builder.Property(flag => flag.Flag).HasMaxLength(ModerationLengths.Code);
    }
}

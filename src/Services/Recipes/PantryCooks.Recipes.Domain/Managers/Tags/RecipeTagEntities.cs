using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Domain.Managers.Tags;

/// <summary>
/// A moderator's override of one tag on one recipe (RP.1.9, RC-07, PC-151): the state it says instead of the computed
/// one, the reason, who and when. One per recipe and tag; setting another replaces it.
/// </summary>
/// <remarks>
/// A permissive override — free of an allergen, suited to a diet — holds only for the lines it was made against: it
/// stores their <see cref="LinesFingerprint"/>, and a read whose lines differ treats it as lapsed and shows the
/// computed state. A cautious one (contains, not suitable, not confirmed) holds whatever the lines become.
/// </remarks>
public sealed class RecipeTagOverride
{
    public Guid RecipeId { get; set; }

    /// <summary>The tag's key, one of <c>RecipeTagRules.All</c>.</summary>
    public string Tag { get; set; } = string.Empty;

    /// <summary>The state the moderator set.</summary>
    public string State { get; set; } = string.Empty;

    /// <summary>Why, in the moderator's words. Required.</summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>What the recipe's lines said when it was set (<c>RecipeTagRules.Fingerprint</c>).</summary>
    public string LinesFingerprint { get; set; } = string.Empty;

    /// <summary>The moderator, or null once their account is deleted (the row stays: it is the recipe's).</summary>
    public Guid? ModeratorAccountId { get; set; }

    public DateTimeOffset SetAt { get; set; }
}

/// <summary>
/// One moderator action on a recipe's tags (RP.1.9, PC-152): append-only, never changed or deleted by any route. The
/// interim record until RP.3.1's admin audit log, which takes these rows over.
/// </summary>
public sealed class RecipeTagAuditEntry
{
    public Guid Id { get; set; }

    public Guid RecipeId { get; set; }

    public string Tag { get; set; } = string.Empty;

    /// <summary><c>set</c> or <c>cleared</c>.</summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>The tag's state a reader saw before the action: computed or overridden.</summary>
    public string FromState { get; set; } = string.Empty;

    /// <summary>The state set, or null when an override was cleared.</summary>
    public string? ToState { get; set; }

    public string Reason { get; set; } = string.Empty;

    /// <summary>The moderator, or null once their account is deleted.</summary>
    public Guid? ActorAccountId { get; set; }

    public DateTimeOffset At { get; set; }
}

/// <summary>What a tag audit entry records a moderator doing.</summary>
public static class RecipeTagAuditActions
{
    public const string Set = "set";

    public const string Cleared = "cleared";
}

/// <summary>The lengths a tag override's columns are bounded by.</summary>
public static class RecipeTagLimits
{
    public const int Tag = 40;

    public const int State = 20;

    /// <summary>A reason is a sentence or two, not an essay.</summary>
    public const int Reason = 500;

    public const int Fingerprint = 64;
}

internal sealed class RecipeTagOverrideConfiguration : IEntityTypeConfiguration<RecipeTagOverride>
{
    public void Configure(EntityTypeBuilder<RecipeTagOverride> builder)
    {
        builder.ToTable("RecipeTagOverrides");
        builder.HasKey(tag => new { tag.RecipeId, tag.Tag });
        builder.Property(tag => tag.Tag).HasMaxLength(RecipeTagLimits.Tag);
        builder.Property(tag => tag.State).IsRequired().HasMaxLength(RecipeTagLimits.State);
        builder.Property(tag => tag.Reason).IsRequired().HasMaxLength(RecipeTagLimits.Reason);
        builder.Property(tag => tag.LinesFingerprint).IsRequired().HasMaxLength(RecipeTagLimits.Fingerprint);
        builder.Property(tag => tag.SetAt).IsRequired();

        builder.HasOne<Recipe>().WithMany()
            .HasForeignKey(tag => tag.RecipeId)
            .OnDelete(DeleteBehavior.Cascade);

        // Whose overrides an account's erasure clears the name from.
        builder.HasIndex(tag => tag.ModeratorAccountId)
            .HasFilter("[ModeratorAccountId] IS NOT NULL")
            .HasDatabaseName("IX_RecipeTagOverrides_Moderator");
    }
}

internal sealed class RecipeTagAuditEntryConfiguration : IEntityTypeConfiguration<RecipeTagAuditEntry>
{
    public void Configure(EntityTypeBuilder<RecipeTagAuditEntry> builder)
    {
        builder.ToTable("RecipeTagAuditEntries");
        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.Id).ValueGeneratedNever();
        builder.Property(entry => entry.Tag).IsRequired().HasMaxLength(RecipeTagLimits.Tag);
        builder.Property(entry => entry.Action).IsRequired().HasMaxLength(RecipeTagLimits.State);
        builder.Property(entry => entry.FromState).IsRequired().HasMaxLength(RecipeTagLimits.State);
        builder.Property(entry => entry.ToState).HasMaxLength(RecipeTagLimits.State);
        builder.Property(entry => entry.Reason).IsRequired().HasMaxLength(RecipeTagLimits.Reason);
        builder.Property(entry => entry.At).IsRequired();

        // No foreign key to the recipe: the log outlives what it is about, as an audit does.
        builder.HasIndex(entry => new { entry.RecipeId, entry.At }).HasDatabaseName("IX_RecipeTagAuditEntries_Recipe");
        builder.HasIndex(entry => entry.ActorAccountId)
            .HasFilter("[ActorAccountId] IS NOT NULL")
            .HasDatabaseName("IX_RecipeTagAuditEntries_Actor");
    }
}

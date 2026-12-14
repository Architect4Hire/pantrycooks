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
/// What the recipe's tag-audit route calls an action (RP.1.9). The actions themselves are the admin audit log's
/// (RP.3.1, <c>AdminAuditActions.RecipeTagOverrideSet</c> and <c>…Cleared</c>); these are the two words that route
/// has always answered with, kept so its shape did not change when the log took the rows over.
/// </summary>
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

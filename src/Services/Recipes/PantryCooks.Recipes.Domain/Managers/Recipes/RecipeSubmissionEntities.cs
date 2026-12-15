using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.BuildingBlocks.Persistence;

namespace PantryCooks.Recipes.Domain.Managers.Recipes;

/// <summary>
/// One time an account sent one of its recipes for moderation (CM-01, RP.3.5): which recipe, which version of it,
/// and when. Append-only — a recipe sent back and sent again is two rows, because it is two things a moderator had
/// to judge.
/// </summary>
/// <remarks>
/// <para>
/// This is what the per-account rate limit is counted from (PC-307): how many an account has sent in a rolling day
/// is a count of its own rows, not a counter in memory that a restart forgets. Counting the recipes themselves
/// would undercount, because a recipe returned and sent again reaches the queue twice and is one row in
/// <see cref="Recipe"/>.
/// </para>
/// <para>
/// Account-owned (<c>.claude/rules/tenancy.md</c>, "Data zones"), so it is <see cref="IAccountOwned"/> with a
/// global query filter on the caller's account: the third filtered table in the <c>recipes</c> schema, after the
/// recipe box's two. An account's deletion takes its rows with it, as it takes the account's unpublished drafts
/// (PC-308) — what is left of a submission once the person is gone is the queue's own record in Community, which
/// keeps the decision and clears the actor.
/// </para>
/// </remarks>
public sealed class RecipeSubmission : IAccountOwned
{
    public Guid Id { get; set; }

    /// <summary>The recipe that was sent. No navigation: the row outlives nothing, but it is read on its own.</summary>
    public Guid RecipeId { get; set; }

    /// <summary>Who sent it: the session's account, never a request field (PC-134).</summary>
    public Guid AccountId { get; set; }

    /// <summary>
    /// The recipe's version as it was sent, which is the version a moderator's decision names. Kept so the author's
    /// own page can say which reading of the recipe is with the moderators.
    /// </summary>
    public int RecipeVersion { get; set; }

    public DateTimeOffset SubmittedAt { get; set; }
}

internal sealed class RecipeSubmissionConfiguration : IEntityTypeConfiguration<RecipeSubmission>
{
    public void Configure(EntityTypeBuilder<RecipeSubmission> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.HasKey(submission => submission.Id);

        // The limit's own query: this account's sends since an instant, newest first.
        builder.HasIndex(submission => new { submission.AccountId, submission.SubmittedAt });

        // And the author's page: every time this recipe was sent.
        builder.HasIndex(submission => new { submission.RecipeId, submission.SubmittedAt });
    }
}

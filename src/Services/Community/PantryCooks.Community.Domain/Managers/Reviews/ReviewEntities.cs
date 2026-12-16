namespace PantryCooks.Community.Domain.Managers.Reviews;

/// <summary>The lengths a review's columns are bounded by (CM-03, RP.3.7).</summary>
public static class ReviewLengths
{
    /// <summary>
    /// The words of a review. Long enough for a cook to say what they changed and how it went, short enough that a
    /// moderator reads one rather than skims it.
    /// </summary>
    public const int Body = 4000;

    /// <summary>The fewest characters that are a review at all, once the spaces are trimmed.</summary>
    public const int MinimumBody = 2;

    /// <summary>A recipe's title, as Recipes' own bound has it (<c>RecipeLengths.Title</c>).</summary>
    public const int RecipeTitle = 200;

    /// <summary>A recipe's slug, as Recipes' own bound has it.</summary>
    public const int RecipeSlug = 200;
}

/// <summary>What a rating may be (CM-03, RP.3.7): whole stars, one to five, as <c>pc-rating</c> offers them.</summary>
public static class RatingBounds
{
    public const int Lowest = 1;

    public const int Highest = 5;

    /// <summary>How many decimals an average is rounded to, in the one place it is worked out.</summary>
    public const int AverageDecimals = 2;
}

/// <summary>
/// One account's rating of one recipe, with the words it may carry (CM-03, RP.3.7). One row per account per recipe,
/// which the database enforces, so "one rating per account per recipe" is a property of the store and not only of the
/// code above it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Published content, not account-owned.</b> A public page shows every account's reviews, which a query filter on
/// the caller's own account would hide — the same reason a published recipe is not <c>IAccountOwned</c> (PC-88). The
/// author key is here for the erasure to find the row by: a deletion clears the author and keeps the row
/// (<c>AccountErasure.Anonymize</c>), so a person leaving does not move a recipe's average.
/// </para>
/// <para>
/// <b>The stars and the words are decided separately.</b> <see cref="Stars"/> counts towards the average from the
/// moment it is written: a number has nothing in it for a moderator to judge, and a cook sees their rating land
/// (RP.3.7, the owner's decision). <see cref="Body"/> is user-generated content and reaches the public only when a
/// person has passed it (<c>.claude/rules/community.md</c>), which is what
/// <see cref="PublishedBody"/> holds.
/// </para>
/// <para>
/// <b>An edit does not unpublish.</b> The words a moderator passed stay in <see cref="PublishedBody"/> while an edit
/// waits, as a published recipe's page stays stable while a new version is reviewed (RC-11): an edit is never a way
/// to take approved words down without a decision, and the page never empties while somebody is typing.
/// </para>
/// </remarks>
internal sealed class RecipeReview
{
    /// <summary>Community's own id for the review. Version 7, so rows are made in time order.</summary>
    public Guid Id { get; set; }

    /// <summary>The recipe rated, as Recipes names it.</summary>
    public Guid RecipeId { get; set; }

    /// <summary>Who rated it, or null once that account has been deleted.</summary>
    public Guid? AuthorAccountId { get; set; }

    /// <summary>One to five whole stars.</summary>
    public int Stars { get; set; }

    /// <summary>The author's latest words, or null for a rating with none. What the author sees and edits.</summary>
    public string? Body { get; set; }

    /// <summary>
    /// Which reading of the words this is: 0 while there have never been any, and raised only when the text changes.
    /// It is the version a queue item is about, so a decision names the words it was made about and a review that has
    /// moved on since is left alone (PC-263).
    /// </summary>
    public int BodyVersion { get; set; }

    /// <summary>One of <c>ReviewBodyStates</c>: where <see cref="Body"/> is.</summary>
    public required string BodyState { get; set; }

    /// <summary>The moderator's words for the state in force, or null.</summary>
    public string? BodyReason { get; set; }

    /// <summary>The words the public reads, or null until a version has been passed.</summary>
    public string? PublishedBody { get; set; }

    /// <summary>Which version those words are, or null.</summary>
    public int? PublishedBodyVersion { get; set; }

    /// <summary>When the words first became public, or null.</summary>
    public DateTimeOffset? PublishedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When the rating or its words last changed. What the public page orders by.</summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Moved by every write; the concurrency token.</summary>
    public int Version { get; set; }
}

/// <summary>
/// A recipe's rating figures (CM-03, RP.3.7): the count and the sum, from which the average is divided.
/// </summary>
/// <remarks>
/// <para>
/// <b>The sum rather than the average</b>, because the figure that has to be added to is the one that is stored: a
/// rating moves the summary with one arithmetic <c>UPDATE</c> of <see cref="RatingSum"/> and
/// <see cref="RatingCount"/>, so two cooks rating the same recipe in the same instant cannot read the same average
/// and write it back over one another (<c>.claude/rules/community.md</c>: aggregates are maintained incrementally).
/// </para>
/// <para>
/// The average itself is stored nowhere. It is <see cref="RatingSum"/> over <see cref="RatingCount"/>, worked out by
/// domain code on every read and on every event, rounded in one place (<see cref="RatingBounds.AverageDecimals"/>).
/// </para>
/// <para>
/// Reconciled nightly from the rows themselves (<c>RatingReconcileSweep</c>): incremental arithmetic is exact in a
/// transaction and not proof against a row somebody repaired by hand, a bug, or a restore. A pass that corrects a
/// figure says so in the log and publishes the recipe's event again.
/// </para>
/// </remarks>
internal sealed class RecipeRatingSummary
{
    /// <summary>The recipe. One row per recipe, created by its first rating.</summary>
    public Guid RecipeId { get; set; }

    /// <summary>How many accounts have rated it.</summary>
    public int RatingCount { get; set; }

    /// <summary>Every star given, added up.</summary>
    public long RatingSum { get; set; }

    /// <summary>How many of those ratings carry words the moderators have published.</summary>
    public int ReviewCount { get; set; }

    /// <summary>
    /// How many times cooks have said they made it (CM-04, RP.3.8): one per check-in, whatever became of its note
    /// and its photographs.
    /// </summary>
    /// <remarks>
    /// On the same row as the ratings, moved by the same arithmetic <c>UPDATE</c> and reconciled by the same nightly
    /// pass, because it is the same question — what a recipe's figures are — and one row per recipe is what keeps
    /// them consistent with each other. A check-in counts from the moment it is written (PC-336), so this is never a
    /// moderated figure; <see cref="MadeItGalleryCount"/> is what the gallery can actually show.
    /// </remarks>
    public int MadeItCount { get; set; }

    /// <summary>How many of those check-ins have content a moderator has published — what the gallery holds.</summary>
    public int MadeItGalleryCount { get; set; }

    /// <summary>Rises with every change; what a consumer orders two messages by.</summary>
    public long Revision { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>When the nightly pass last read this recipe's rows, or null before the first one.</summary>
    public DateTimeOffset? ReconciledAt { get; set; }
}

/// <summary>
/// Community's copy of one published recipe (CM-03, RP.3.7): what makes "you may rate a recipe that is public" a
/// question Community can answer without calling Recipes on every write.
/// </summary>
/// <remarks>
/// <para>
/// Kept from <c>Recipes.RecipeVersionPublished</c> and <c>Recipes.RecipeHidden</c>, and filled once from Recipes'
/// internal read of the published recipes when the service starts, exactly as Search fills its own copy (PC-179).
/// Without it anyone could post words about any id at all and put them straight into the moderators' queue.
/// </para>
/// <para>
/// A hidden recipe keeps its row, marked <see cref="Hidden"/>, rather than losing it: a publication message that was
/// already in flight when the recipe was taken down must not put it back
/// (<c>.claude/rules/messaging.md</c>, "Consuming"), and the revision on the row is what decides which message is
/// newer.
/// </para>
/// <para>
/// Published content: the title and the slug are what every visitor already reads on the recipe's own page. Nothing
/// about an author — Recipes sends none (PC-181).
/// </para>
/// </remarks>
internal sealed class CommunityRecipe
{
    public Guid RecipeId { get; set; }

    /// <summary>The revision of the message this row was written from; an older one is ignored.</summary>
    public long Revision { get; set; }

    /// <summary>The author's title, as the queue's row and the author's own list show it.</summary>
    public required string Title { get; set; }

    /// <summary>The slug its page is read by.</summary>
    public required string Slug { get; set; }

    /// <summary>
    /// The account that wrote it, as <c>Recipes.RecipeVersionPublished.v1</c> names it (RP.3.9), or null for a
    /// recipe nobody is named for — one whose author has been deleted, or one published before Recipes carried the
    /// field.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is what lets a cook's public profile list the recipes they wrote without Community calling Recipes and
    /// without a page-render hop (CM-08, RP.3.9). It is <b>not</b> a byline: Recipes sends no name, and the name on
    /// a profile is the profile's own.
    /// </para>
    /// <para>
    /// It is the first thing about a person in this copy, so the copy joins the account-data list's
    /// <c>Anonymize</c> column with it: the deletion clears the key and keeps the row, because the recipe is public
    /// content that outlives its author (PC-137) and Community must not forget that a recipe is public.
    /// </para>
    /// </remarks>
    public Guid? AuthorAccountId { get; set; }

    /// <summary>Whether it has left the public. A hidden recipe takes no new ratings.</summary>
    public bool Hidden { get; set; }

    public DateTimeOffset PublishedAt { get; set; }

    /// <summary>When Community applied the message.</summary>
    public DateTimeOffset ReceivedAt { get; set; }
}

/// <summary>
/// How far a fill of Community's copy has read (CM-03, RP.3.7), as Search keeps its own (PC-179): one row per fill,
/// so a fill stopped part-way resumes after the last page it committed rather than starting again or being taken for
/// finished.
/// </summary>
internal sealed class CommunityBackfill
{
    /// <summary>What is being filled: <see cref="PublishedRecipes"/>.</summary>
    public required string Name { get; set; }

    /// <summary>The last recipe id read, to ask after next; null before the first page.</summary>
    public Guid? ResumeAfter { get; set; }

    /// <summary>When the last page was applied, or null while the fill is unfinished.</summary>
    public DateTimeOffset? CompletedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>The fill of Community's copy of the published recipes.</summary>
    public const string PublishedRecipes = "recipes";
}

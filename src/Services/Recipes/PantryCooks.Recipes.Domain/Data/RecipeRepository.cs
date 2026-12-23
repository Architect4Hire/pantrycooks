using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Analytics;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Persistence.Projections;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Media.Contracts;
using PantryCooks.Recipes.Domain.Managers.Assist;
using PantryCooks.Recipes.Domain.Managers.Ingredients;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Domain.Managers.Pictures;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Domain.Managers.Tags;
using PantryCooks.Recipes.Domain.Managers.Taxonomy;
using PantryCooks.Recipes.Domain.Managers.Views;

namespace PantryCooks.Recipes.Domain.Data;

/// <summary>
/// Recipes' EF queries and writes. A recipe is published content, so there is no global owner filter to lean on
/// (<see cref="RecipesDbContext"/>): a read either names a publication state, and returns only a published recipe
/// (<see cref="FindPublishedBySlugAsync"/>, <see cref="FindPublishedByIdAsync"/>), or is an editor's
/// (<see cref="FindForEditorAsync"/>, <see cref="ListForEditorAsync"/>) and sees a recipe in any state. There is no
/// third kind, and the public paths never call an editor's read.
/// </summary>
internal interface IRecipeRepository
{
    /// <summary>Which recipe a slug names, and whether it is the recipe's current one. Null for an unknown slug.</summary>
    Task<SlugOwner?> FindSlugAsync(string slug, CancellationToken cancellationToken);

    /// <summary>How many recipes the sitemap lists (RP.1.12).</summary>
    Task<int> CountSitemapAsync(CancellationToken cancellationToken);

    /// <summary>The latest change to any recipe in the sitemap's slice <paramref name="skip"/>..+<paramref name="take"/>.</summary>
    Task<DateTimeOffset?> SitemapSliceLastModifiedAsync(int skip, int take, CancellationToken cancellationToken);

    /// <summary>The sitemap's slice <paramref name="skip"/>..+<paramref name="take"/>, in publication order.</summary>
    Task<List<RecipeSitemapRow>> ListSitemapSliceAsync(int skip, int take, CancellationToken cancellationToken);

    /// <summary>
    /// The published recipe a slug names, with its pictures. Null for a draft, a hidden or a retired one, so a
    /// visitor cannot tell one from a recipe that does not exist.
    /// </summary>
    Task<RecipeRecord?> FindPublishedBySlugAsync(string slug, CancellationToken cancellationToken);

    /// <summary>
    /// The same read by id, for the recipe a retired slug was renamed from: held to the same publication condition,
    /// so a redirect never reaches a recipe the slug read could not.
    /// </summary>
    Task<RecipeRecord?> FindPublishedByIdAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>The recipe as an editor sees it, in any state. Null when there is no such recipe.</summary>
    Task<RecipeRecord?> FindForEditorAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>The editors' list, by slug, from <paramref name="cursor"/> exclusive; one more than asked for.</summary>
    Task<List<RecipeSummaryRecord>> ListForEditorAsync(
        string? status, string? query, string? cursor, int take, CancellationToken cancellationToken);

    /// <summary>
    /// Whether the slug has ever been issued to a recipe other than <paramref name="exceptRecipeId"/>. A slug is
    /// never reused, so this covers retired slugs too.
    /// </summary>
    Task<bool> IsSlugTakenAsync(string slug, Guid? exceptRecipeId, CancellationToken cancellationToken);

    /// <summary>
    /// What each of <paramref name="assetIds"/> was uploaded for, as Media published it. An id the projection does
    /// not hold is absent from the answer, which is what tells "not ready" from "ready, but not a photograph".
    /// </summary>
    Task<Dictionary<Guid, string>> PurposesOfAsync(IReadOnlyList<Guid> assetIds, CancellationToken cancellationToken);

    /// <summary>
    /// Which account uploaded each of <paramref name="assetIds"/>, as Media published it (RP.3.5). An id the
    /// projection does not hold is absent from the answer. What a member's own submission is held to: a recipe of
    /// theirs shows photographs of theirs (PC-310).
    /// </summary>
    Task<Dictionary<Guid, Guid>> OwnersOfAsync(IReadOnlyList<Guid> assetIds, CancellationToken cancellationToken);

    /// <summary>
    /// How a page names each of <paramref name="ingredientIds"/>, from the projection of Catalog's ingredients: the
    /// key and the word a cook reads. An id the projection has not heard of is absent (RP.3.5's preview).
    /// </summary>
    Task<Dictionary<Guid, IngredientRef>> DescribeIngredientsAsync(
        IReadOnlyCollection<Guid> ingredientIds, CancellationToken cancellationToken);

    /// <summary>
    /// One of an account's own community submissions, in any state (RP.3.5, CM-01). Null for a recipe another
    /// account wrote, for an editorial or syndicated one, and for a recipe that does not exist: the same answer
    /// either way, so no route tells an inaccessible recipe from a missing one.
    /// </summary>
    Task<RecipeRecord?> FindForAuthorAsync(Guid recipeId, Guid accountId, CancellationToken cancellationToken);

    /// <summary>
    /// An account's own community submissions, newest <b>started</b> first and then by id, after
    /// <paramref name="cursor"/>; one more than asked for. Every state, because waiting, refused and published are
    /// all what the author is looking for.
    /// </summary>
    /// <remarks>
    /// Ordered and paged by when each was created, which never changes. Paging by when it last changed would skip
    /// rows: a draft the author edits while reading page two moves to the top, behind the cursor, and is never
    /// answered (<c>.claude/rules/api-contract.md</c>: a changing dataset wants a stable cursor).
    /// </remarks>
    Task<List<RecipeSummaryRecord>> ListForAuthorAsync(
        Guid accountId, (DateTimeOffset CreatedAt, Guid Id)? cursor, int take, CancellationToken cancellationToken);

    /// <summary>
    /// How many community recipes this account has that it has never sent and that are not public: the drafts in
    /// hand, which the open-draft limit is counted from (PC-307).
    /// </summary>
    Task<int> CountOpenDraftsAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>
    /// How many times this account has sent a recipe for moderation since <paramref name="since"/>, counted from
    /// its own <see cref="RecipeSubmission"/> rows: a recipe sent, returned and sent again counts twice, because it
    /// reached the queue twice (PC-307).
    /// </summary>
    Task<int> CountSubmissionsSinceAsync(Guid accountId, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>
    /// When this account's oldest send still inside the window happened, or null when it has sent nothing in it.
    /// What the allowance's rollover is a day after: the window rolls, so the count falls when that send ages out
    /// and not a day from now (PC-307).
    /// </summary>
    Task<DateTimeOffset?> OldestSubmissionSinceAsync(
        Guid accountId, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>
    /// Moves the recipe to <c>submitted</c> from the version its author read and records that they sent it. False,
    /// having written nothing, when the recipe has gone or has moved on. The caller owns the transaction, which also
    /// writes <c>Recipes.RecipeSubmitted</c> to the outbox.
    /// </summary>
    Task<bool> SubmitAsync(
        Guid recipeId, int version, Guid accountId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Writes the recipe, its first slug and its gallery as a draft. The caller owns the transaction.</summary>
    Task AddAsync(
        Guid recipeId, RecipeContent content, string slug, RecipeOrigin origin, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Saves the recipe from the version the editor read. False, having written nothing, when the recipe has gone
    /// or has moved on; a slug different from the current one retires the old one and keeps it redirecting.
    /// </summary>
    /// <param name="keepFormerSlug">
    /// Whether a slug this save replaces keeps redirecting. True for every editor's rename: a link someone wrote
    /// down must keep working. False only where the slug being replaced was never reachable — a community draft
    /// whose slug follows its title until the recipe is first published (RP.3.5, PC-306) — and then the row is
    /// deleted rather than retired, so an abandoned draft title does not consume a slug for good.
    /// </param>
    Task<bool> SaveAsync(
        Guid recipeId, RecipeContent content, int version, DateTimeOffset now, CancellationToken cancellationToken,
        bool keepFormerSlug = true);

    /// <summary>
    /// Writes the publication Business decided: the state, the instant it first became public and the instant it
    /// last changed. False, having written nothing, when the recipe has gone or has moved on.
    /// </summary>
    Task<bool> MarkPublishedAsync(
        Guid recipeId, int version, DateTimeOffset publishedAt, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the state a moderation decision puts the recipe in (RP.3.2): published, hidden, or back to a draft for
    /// its author. False, having written nothing, when the recipe has gone or has moved on.
    /// </summary>
    /// <param name="publishedAt">
    /// The instant the recipe first became public, where this decision settles it; null leaves it as it is.
    /// </param>
    Task<bool> MarkModeratedAsync(
        Guid recipeId, int version, string status, DateTimeOffset? publishedAt, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Writes the test kitchen's verdict as Editorial published it (ED-01, RP.4.2): the instant it was marked tested
    /// — or null to take the mark off — and the tester's notes.
    /// </summary>
    /// <param name="revision">
    /// The verdict's place in the recipe's sequence; a verdict no newer than the one in effect writes nothing.
    /// <b>0 means this service's own mark</b> — the development seeder's — which any verdict from Editorial then
    /// supersedes, because Editorial's own first verdict is revision 1.
    /// </param>
    /// <returns>
    /// What it did, <b>decided from the row this call itself loaded</b>: the caller audits and republishes only a
    /// change, and a reading taken before this transaction could be of a state another verdict has since left.
    /// </returns>
    Task<TestKitchenWrite> ApplyTestKitchenAsync(
        Guid recipeId, long revision, DateTimeOffset? testedAt, string? notes, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Writes a person's reading of one line (PC-145) from the version they read, and moves the recipe's version on.
    /// <see cref="LineWrite.UnknownLine"/> when the recipe has no such line, <see cref="LineWrite.Stale"/> when the
    /// recipe has gone or moved on; nothing is written either way.
    /// </summary>
    Task<LineWrite> ConfirmLineAsync(
        Guid recipeId, int version, Guid lineId, LineParse parse, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Lines the parser should read again without waiting for a save (PC-145's sweep): never parsed, waiting for a
    /// person, or parsed by an older grammar — never a person's confirmation. In id order after
    /// <paramref name="afterLineId"/>; at most <paramref name="take"/>. Whatever recipe they are in: parsing is no one's
    /// business but the line's.
    /// </summary>
    Task<List<RecipeIngredientLineRecord>> ListLinesToParseAsync(Guid? afterLineId, int take, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the sweep's parse onto one line, only if its text is still <paramref name="text"/> and no person has
    /// confirmed it since it was read — one conditional statement, so a save or a confirmation racing the sweep wins.
    /// False when the line changed, went, or already held this parse.
    /// </summary>
    Task<bool> WriteSweptParseAsync(Guid lineId, string text, LineParse parse, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// The review queue (PC-145): lines waiting for a person, oldest parse first and then by id, after
    /// <paramref name="after"/>, in recipes staff may see. One more than asked for.
    /// </summary>
    Task<List<LineReviewRecord>> ListForReviewAsync(
        (DateTimeOffset ParsedAt, Guid LineId)? after, int take, CancellationToken cancellationToken);

    /// <summary>
    /// Stages the account's erasure from the recipes it wrote (PC-137): a private copy — imported or AI-adapted — is
    /// the account's own and is deleted; every other recipe stays and loses its author, touched. Not saved: the
    /// erasure saves it with its answer.
    /// </summary>
    /// <returns>How many recipes lost their author or went.</returns>
    Task<int> StageAuthorErasureAsync(Guid accountId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Stages the deletion of every record of this account having sent a recipe for moderation (RP.3.5): the
    /// account's own, so it goes with the account. Not saved: the erasure saves it with its answer.
    /// </summary>
    /// <returns>How many rows went.</returns>
    Task<int> StageSubmissionErasureAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>
    /// Stages the deletion of every record of this account having asked for a draft to be read over (RP.3.6): the
    /// account's own, so it goes with the account. Not saved.
    /// </summary>
    /// <returns>How many rows went.</returns>
    Task<int> StageAssistErasureAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>Stages clearing the account from every tag override and tag audit entry it made (RP.1.9). Not saved.</summary>
    Task StageModeratorErasureAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>
    /// Sets (or, with <paramref name="wanted"/> null, clears) one tag's override and appends its audit entry, from the
    /// version the moderator read, moving the recipe's version on — one save. False, having written nothing, when the
    /// recipe has gone or moved on, or is an account's private copy.
    /// </summary>
    Task<bool> SetTagOverrideAsync(
        Guid recipeId, int version, RecipeTagOverride? wanted, string tag, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Writes Media's facts about one ready picture, renditions and all. Idempotent, and it ignores an event older
    /// than what the projection holds.
    /// </summary>
    Task ProjectPictureAsync(PictureUpdate update, CancellationToken cancellationToken);

    /// <summary>Whether this account's pictures have been erased, so nothing of theirs may be projected (PC-101).</summary>
    Task<bool> IsAccountErasedAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the account's tombstone, so every projection path refuses from now on. Committed before anything is
    /// deleted: a picture already in flight must find it rather than race the deletion (PC-101).
    /// </summary>
    Task TombstoneAccountAsync(Guid accountId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Every picture the projection holds for an account, so one pass can erase exactly those.</summary>
    Task<IReadOnlyList<Guid>> ListPictureIdsOfAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>
    /// Takes the named pictures off every recipe that showed them and deletes their projected rows. A recipe that
    /// loses a picture is touched, because what a page shows has changed.
    /// </summary>
    /// <returns>How many pictures went.</returns>
    Task<int> ErasePicturesAsync(
        IReadOnlyList<Guid> assetIds, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Raises a published recipe's <c>PublicRevision</c> by one and answers the new value, or null when the recipe is
    /// not published or not from a public source (PC-178). Run inside the caller's transaction: the row stays locked
    /// until it commits, so a later revision is always the later commit.
    /// </summary>
    Task<long?> AdvancePublicRevisionAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>
    /// Advances the recipe's public revision whatever state it is now in, and answers the new one, for a message
    /// about a recipe that has just left the public (RP.3.2): <c>Recipes.RecipeHidden.v1</c> carries a revision from
    /// the same sequence as its publications, so a publication delivered late cannot put a hidden recipe back.
    /// </summary>
    Task<long?> AdvanceRevisionAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>The published recipes whose hero picture is one of <paramref name="assetIds"/>.</summary>
    Task<List<Guid>> ListPublishedShowingAsync(IReadOnlyCollection<Guid> assetIds, CancellationToken cancellationToken);

    /// <summary>The recipe an ingredient line belongs to, or null when there is no such line.</summary>
    Task<Guid?> RecipeOfLineAsync(Guid lineId, CancellationToken cancellationToken);

    /// <summary>A page of published recipes from public sources, by id after <paramref name="after"/>, with their revisions.</summary>
    Task<List<(Guid Id, long Revision)>> ListPublishedRevisionsAsync(Guid? after, int take, CancellationToken cancellationToken);

    /// <summary>
    /// The next recipes, in any state, that name a term merged into another this service holds (AD-04, RP.4.5) — on the
    /// recipe itself or in a proposal nobody has answered. Rewriting them takes them out of this list, which is why it
    /// needs no place to resume from: what is left to do is always exactly what it answers.
    /// </summary>
    Task<List<Guid>> ListNamingMergedTermsAsync(int take, CancellationToken cancellationToken);

    /// <summary>
    /// Makes each of <paramref name="recipeIds"/> name the survivor wherever it names a merged term: once, in the
    /// earlier place when it named both, with the facet's places closed up. Not saved.
    /// </summary>
    Task StageSurvivingTermsAsync(IReadOnlyCollection<Guid> recipeIds, CancellationToken cancellationToken);

    /// <summary>
    /// The oldest ingredients queued for a tag refresh and where each pass had reached (RP.1.16, PC-197), oldest
    /// first. Tracked: the sweep writes the place it reaches back onto the same row.
    /// </summary>
    Task<List<RecipeTagRefresh>> ListTagRefreshesAsync(int take, CancellationToken cancellationToken);

    /// <summary>
    /// A page of the published recipes one of <paramref name="ingredientIds"/> is a trusted-parse line of, by id
    /// after <paramref name="after"/>: whose diet tags and allergen flags the changed answers may have moved.
    /// </summary>
    Task<List<Guid>> ListPublishedUsingIngredientsAsync(
        IReadOnlyCollection<Guid> ingredientIds, Guid? after, int take, CancellationToken cancellationToken);

    /// <summary>
    /// <paramref name="ingredientId"/> and every ingredient merged into it: a line naming a duplicate is judged by
    /// the survivor's answers (RP.1.9, PC-155), so a change to those moves that line's recipe too.
    /// </summary>
    Task<List<Guid>> ListIngredientAndMergedAsync(Guid ingredientId, CancellationToken cancellationToken);

    /// <summary>Marks how far a pass has reached, or removes the row when it has finished. Staged, not saved.</summary>
    void StageTagRefreshProgress(RecipeTagRefresh refresh, Guid? resumeAfter, bool finished);

    /// <summary>
    /// The most-viewed recipes of a window, as Recipes' own funnel rows counted them (RP.1.17, PC-202): its own
    /// schema's <c>AnalyticsEvents</c>, through the funnel's reader, and no other service's rows.
    /// </summary>
    Task<AnalyticsIdCounts> TopViewedAsync(
        DateTimeOffset from, DateTimeOffset to, int top, int maxRows, CancellationToken cancellationToken);

    /// <summary>
    /// Which of <paramref name="recipeIds"/> are published from a public source now: a recipe viewed last Tuesday
    /// and hidden since is not named in a snapshot a consumer would rank it from.
    /// </summary>
    Task<List<Guid>> ListPublishedAmongAsync(IReadOnlyCollection<Guid> recipeIds, CancellationToken cancellationToken);
}

internal sealed class RecipeRepository(RecipesDbContext context) : IRecipeRepository
{
    /// <summary>
    /// The sources any read here may return, a visitor's or staff's. A private copy — imported or AI-adapted — is
    /// never answered to a visitor, even if a row ever claimed to be published (PC-136); and it is one account's own,
    /// which no platform role may read (<c>.claude/rules/auth.md</c>), so the editors' reads leave it out too.
    /// </summary>
    private static readonly string[] PublishableSources = [.. RecipeSources.Publishable];

    /// <summary>
    /// What a sitemap lists (RP.1.12, PC-170): published recipes whose canonical URL is PantryCooks' own page — never
    /// a draft, a submission, a hidden or a retired recipe, never a private copy (imported or AI-adapted) whatever
    /// its row claims, and never a syndicated recipe, whose canonical URL is its source's. In publication order, then
    /// by id, so a new recipe joins the last page and the pages before it keep their recipes.
    /// </summary>
    private static readonly string[] OwnCanonicalSources = [.. RecipeSources.OwnCanonical];

    private IOrderedQueryable<Recipe> Sitemap() =>
        context.Recipes.AsNoTracking()
            .Where(recipe => recipe.Status == RecipeStatuses.Published && OwnCanonicalSources.Contains(recipe.Source))
            .OrderBy(recipe => recipe.PublishedAt).ThenBy(recipe => recipe.Id);

    public Task<int> CountSitemapAsync(CancellationToken cancellationToken) =>
        context.Recipes.AsNoTracking()
            .CountAsync(
                recipe => recipe.Status == RecipeStatuses.Published && OwnCanonicalSources.Contains(recipe.Source),
                cancellationToken);

    public async Task<DateTimeOffset?> SitemapSliceLastModifiedAsync(int skip, int take, CancellationToken cancellationToken) =>
        await Sitemap().Skip(skip).Take(take)
            .OrderByDescending(recipe => recipe.UpdatedAt)
            .Select(recipe => (DateTimeOffset?)recipe.UpdatedAt)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public Task<List<RecipeSitemapRow>> ListSitemapSliceAsync(int skip, int take, CancellationToken cancellationToken) =>
        Sitemap().Skip(skip).Take(take)
            .Select(recipe => new RecipeSitemapRow(recipe.Slug, recipe.UpdatedAt))
            .ToListAsync(cancellationToken);

    public async Task<SlugOwner?> FindSlugAsync(string slug, CancellationToken cancellationToken) =>
        await context.RecipeSlugs.AsNoTracking()
            .Where(row => row.Slug == slug)
            .Select(row => new SlugOwner(row.RecipeId, row.IsCurrent))
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public Task<RecipeRecord?> FindPublishedBySlugAsync(string slug, CancellationToken cancellationToken) =>
        RecipeAsync(
            context.Recipes.AsNoTracking()
                .Where(recipe => recipe.Slug == slug && recipe.Status == RecipeStatuses.Published
                    && PublishableSources.Contains(recipe.Source)),
            cancellationToken);

    public Task<RecipeRecord?> FindPublishedByIdAsync(Guid recipeId, CancellationToken cancellationToken) =>
        RecipeAsync(
            context.Recipes.AsNoTracking()
                .Where(recipe => recipe.Id == recipeId && recipe.Status == RecipeStatuses.Published
                    && PublishableSources.Contains(recipe.Source)),
            cancellationToken);

    public Task<RecipeRecord?> FindForEditorAsync(Guid recipeId, CancellationToken cancellationToken) =>
        RecipeAsync(
            context.Recipes.AsNoTracking().Where(recipe => recipe.Id == recipeId && PublishableSources.Contains(recipe.Source)),
            cancellationToken);

    public Task<List<RecipeSummaryRecord>> ListForEditorAsync(
        string? status, string? query, string? cursor, int take, CancellationToken cancellationToken)
    {
        var recipes = context.Recipes.AsNoTracking().Where(recipe => PublishableSources.Contains(recipe.Source));

        if (status is not null)
        {
            recipes = recipes.Where(recipe => recipe.Status == status);
        }

        if (query is not null)
        {
            recipes = recipes.Where(recipe => recipe.Title.Contains(query) || recipe.Slug.Contains(query));
        }

        if (cursor is not null)
        {
            recipes = recipes.Where(recipe => recipe.Slug.CompareTo(cursor) > 0);
        }

        return recipes
            .OrderBy(recipe => recipe.Slug)
            .Take(take)
            .Select(recipe => new RecipeSummaryRecord(
                recipe.Id, recipe.Slug, recipe.Title, recipe.Status, recipe.HeroPictureAssetId != null, recipe.UpdatedAt))
            .ToListAsync(cancellationToken);
    }

    public Task<RecipeRecord?> FindForAuthorAsync(Guid recipeId, Guid accountId, CancellationToken cancellationToken) =>
        RecipeAsync(AuthorsOwn(accountId).Where(recipe => recipe.Id == recipeId), cancellationToken);

    public Task<List<RecipeSummaryRecord>> ListForAuthorAsync(
        Guid accountId, (DateTimeOffset CreatedAt, Guid Id)? cursor, int take, CancellationToken cancellationToken)
    {
        var recipes = AuthorsOwn(accountId);

        if (cursor is { } after)
        {
            // Newest started first, with the id breaking a tie, so two recipes created in the same instant are paged
            // through rather than one of them skipped — and a row the author edits meanwhile does not move.
            recipes = recipes.Where(recipe =>
                recipe.CreatedAt < after.CreatedAt
                || (recipe.CreatedAt == after.CreatedAt && recipe.Id.CompareTo(after.Id) > 0));
        }

        return recipes
            .OrderByDescending(recipe => recipe.CreatedAt)
            .ThenBy(recipe => recipe.Id)
            .Take(take)
            .Select(recipe => new RecipeSummaryRecord(
                recipe.Id,
                recipe.Slug,
                recipe.Title,
                recipe.Status,
                recipe.HeroPictureAssetId != null,
                recipe.UpdatedAt,
                recipe.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public Task<int> CountOpenDraftsAsync(Guid accountId, CancellationToken cancellationToken) =>
        AuthorsOwn(accountId)
            .CountAsync(recipe => recipe.Status == RecipeStatuses.Draft && recipe.PublishedAt == null, cancellationToken);

    public Task<int> CountSubmissionsSinceAsync(Guid accountId, DateTimeOffset since, CancellationToken cancellationToken) =>
        context.RecipeSubmissions.AsNoTracking()
            .CountAsync(submission => submission.AccountId == accountId && submission.SubmittedAt >= since, cancellationToken);

    public async Task<DateTimeOffset?> OldestSubmissionSinceAsync(
        Guid accountId, DateTimeOffset since, CancellationToken cancellationToken)
    {
        var oldest = await context.RecipeSubmissions.AsNoTracking()
            .Where(submission => submission.AccountId == accountId && submission.SubmittedAt >= since)
            .OrderBy(submission => submission.SubmittedAt)
            .Select(submission => (DateTimeOffset?)submission.SubmittedAt)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

        return oldest;
    }

    public async Task<bool> SubmitAsync(
        Guid recipeId, int version, Guid accountId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var recipe = await context.Recipes
            .SingleOrDefaultAsync(row => row.Id == recipeId, cancellationToken).ConfigureAwait(false);

        if (recipe is null || recipe.Version != version)
        {
            return false;
        }

        recipe.Status = RecipeStatuses.Submitted;
        Touch(recipe, now);

        // Append-only: a recipe sent, returned and sent again is two rows, because it was judged twice (PC-307).
        context.RecipeSubmissions.Add(new RecipeSubmission
        {
            Id = Guid.CreateVersion7(),
            RecipeId = recipeId,
            AccountId = accountId,
            RecipeVersion = recipe.Version,
            SubmittedAt = now,
        });

        return true;
    }

    /// <summary>
    /// Deletes every record of this account having sent a recipe (RP.3.5). The account's own, so it goes with the
    /// account; what is left of a submission is the queue's record in Community, which keeps the decision and clears
    /// the actor. Not saved: the erasure saves it with its answer.
    /// </summary>
    /// <returns>How many rows went.</returns>
    public async Task<int> StageSubmissionErasureAsync(Guid accountId, CancellationToken cancellationToken)
    {
        // `IgnoreQueryFilters` for an erasure, which `.claude/rules/tenancy.md` lists as a permitted path: the
        // handler for Identity's deletion acts as the service and has no account of its own, so the filter would
        // answer nothing and these rows would outlive the person. Every row read is named by the account being
        // erased, and nothing is read for any other.
        var sent = await context.RecipeSubmissions.IgnoreQueryFilters()
            .Where(submission => submission.AccountId == accountId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        context.RecipeSubmissions.RemoveRange(sent);
        return sent.Count;
    }

    /// <summary>
    /// Deletes every record of this account having asked for one of its drafts to be read over (AI-04, RP.3.6). The
    /// account's own, so it goes with the account; the proposals themselves are the recipe's and name nobody. Not
    /// saved: the erasure saves it with its answer.
    /// </summary>
    /// <returns>How many rows went.</returns>
    public async Task<int> StageAssistErasureAsync(Guid accountId, CancellationToken cancellationToken)
    {
        // `IgnoreQueryFilters` for the same reason as the submissions above, and under the same listed exemption:
        // the deletion's handler acts as the service and has no account, so the filter would answer nothing and
        // these rows would outlive the person — which they did until the isolation audit found it.
        var asked = await context.RecipeAssistRequests.IgnoreQueryFilters()
            .Where(request => request.AccountId == accountId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        context.RecipeAssistRequests.RemoveRange(asked);
        return asked.Count;
    }

    /// <summary>
    /// The recipes one account may read as their author (RP.3.5): the community recipes it wrote, in any state.
    /// Never an editorial or syndicated recipe, whoever the row names, and never an imported or AI-adapted copy,
    /// which is a different thing the account owns and not a submission.
    /// </summary>
    private IQueryable<Recipe> AuthorsOwn(Guid accountId) =>
        context.Recipes.AsNoTracking()
            .Where(recipe => recipe.AuthorAccountId == accountId && recipe.Source == RecipeSources.Community);

    public Task<bool> IsSlugTakenAsync(string slug, Guid? exceptRecipeId, CancellationToken cancellationToken) =>
        context.RecipeSlugs.AsNoTracking()
            .AnyAsync(row => row.Slug == slug && (exceptRecipeId == null || row.RecipeId != exceptRecipeId), cancellationToken);

    public async Task<Dictionary<Guid, string>> PurposesOfAsync(
        IReadOnlyList<Guid> assetIds, CancellationToken cancellationToken)
    {
        if (assetIds.Count == 0)
        {
            return [];
        }

        var known = await context.RecipePictures.AsNoTracking()
            .Where(picture => assetIds.Contains(picture.AssetId))
            .Select(picture => new { picture.AssetId, picture.Purpose })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return known.ToDictionary(picture => picture.AssetId, picture => picture.Purpose);
    }

    public Task<Dictionary<Guid, IngredientRef>> DescribeIngredientsAsync(
        IReadOnlyCollection<Guid> ingredientIds, CancellationToken cancellationToken) =>
        IngredientDescriptions.DescribeAsync(context, ingredientIds, IngredientLineGrammar.Locale, cancellationToken);

    public async Task<Dictionary<Guid, Guid>> OwnersOfAsync(
        IReadOnlyList<Guid> assetIds, CancellationToken cancellationToken)
    {
        if (assetIds.Count == 0)
        {
            return [];
        }

        var known = await context.RecipePictures.AsNoTracking()
            .Where(picture => assetIds.Contains(picture.AssetId))
            .Select(picture => new { picture.AssetId, picture.OwnerAccountId })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return known.ToDictionary(picture => picture.AssetId, picture => picture.OwnerAccountId);
    }

    public async Task AddAsync(
        Guid recipeId, RecipeContent content, string slug, RecipeOrigin origin, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var recipe = new Recipe
        {
            Id = recipeId,
            Slug = slug,
            Title = content.Title,
            Summary = content.Summary,

            // A recipe is created as a draft, whoever created it: nothing is public until someone publishes it.
            Status = RecipeStatuses.Draft,
            HeroPictureAssetId = content.HeroPictureAssetId,
            AuthorAccountId = origin.AuthorAccountId,
            Source = origin.Source,
            CreatedAt = now,
            UpdatedAt = now,
        };

        WriteFacts(recipe, content.Facts);
        context.Recipes.Add(recipe);

        context.RecipeSlugs.Add(new RecipeSlug
        {
            Slug = slug,
            RecipeId = recipeId,
            IsCurrent = true,
            CreatedAt = now,
        });

        AddGallery(recipeId, content.GalleryAssetIds, now);

        // Every group, line and step is new on a create, whatever the drafts say: Business has already refused an
        // id, because there is nothing yet for one to identify. A create is given a list of each kind for the same
        // reason — "leave it alone" has no meaning when there is nothing there (PC-116).
        AddIngredientGroups(recipeId, content.IngredientGroups!, now);
        AddStepGroups(recipeId, content.StepGroups!, now);

        foreach (var term in content.Terms)
        {
            context.RecipeTaxonomyTerms.Add(new RecipeTaxonomyTerm { RecipeId = recipeId, TermId = term.TermId, Position = term.Position });
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> SaveAsync(
        Guid recipeId, RecipeContent content, int version, DateTimeOffset now, CancellationToken cancellationToken,
        bool keepFormerSlug = true)
    {
        var recipe = await context.Recipes
            .SingleOrDefaultAsync(row => row.Id == recipeId, cancellationToken).ConfigureAwait(false);

        if (recipe is null || recipe.Version != version)
        {
            return false;
        }

        recipe.Title = content.Title;
        recipe.Summary = content.Summary;
        recipe.HeroPictureAssetId = content.HeroPictureAssetId;
        WriteFacts(recipe, content.Facts);
        recipe.UpdatedAt = now;
        recipe.Version++;

        if (content.Slug is { } slug && !string.Equals(slug, recipe.Slug, StringComparison.Ordinal))
        {
            await RenameAsync(recipe, slug, now, keepFormerSlug, cancellationToken).ConfigureAwait(false);
        }

        var gallery = await context.RecipeGalleryItems
            .Where(item => item.RecipeId == recipeId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        // Rewritten rather than merged: positions are contiguous from 1, and a reorder changes most of them anyway.
        context.RecipeGalleryItems.RemoveRange(gallery);
        AddGallery(recipeId, content.GalleryAssetIds, now);

        // Null means the recipe's grouping, its lines and its steps are left exactly as they are (PC-116), so the
        // rows are not read and not written. A reference to a line this save removed still goes, below.
        if (content.IngredientGroups is { } ingredientGroups)
        {
            await ApplyIngredientGroupsAsync(recipeId, ingredientGroups, now, cancellationToken).ConfigureAwait(false);
        }

        if (content.StepGroups is { } stepGroups)
        {
            await ApplyStepGroupsAsync(recipeId, stepGroups, now, cancellationToken).ConfigureAwait(false);
        }

        await ApplyTermsAsync(recipeId, content.Terms, cancellationToken).ConfigureAwait(false);

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<TestKitchenWrite> ApplyTestKitchenAsync(
        Guid recipeId, long revision, DateTimeOffset? testedAt, string? notes, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var recipe = await context.Recipes
            .SingleOrDefaultAsync(row => row.Id == recipeId, cancellationToken).ConfigureAwait(false);

        // No version is named: this is not a caller acting on a reading but the owner of the verdict telling Recipes
        // what it now says. What orders two verdicts is the revision, and one no newer than the one in effect writes
        // nothing — a duplicate delivery, or one overtaken by a verdict already applied. Revision 0 is this service's
        // own mark and is written whatever is there, Editorial's numbering starting at 1.
        if (recipe is null || (revision > 0 && recipe.TestRevision >= revision))
        {
            return TestKitchenWrite.Ignored;
        }

        // What a reader of the recipe will see differently, read from **this** row inside this transaction. The
        // Business read the recipe before the call, and a verdict applied meanwhile would have made that reading a
        // description of a state the recipe has left — so a withdrawal and a re-test racing each other would leave
        // Search's badge saying the opposite of the page's.
        var was = recipe.TestedAt is not null;
        var tested = testedAt is not null;
        var changed = was != tested || (tested && !string.Equals(recipe.TesterNotes, notes, StringComparison.Ordinal));

        recipe.TestedAt = testedAt;
        recipe.TesterNotes = notes;
        recipe.TestRevision = revision;
        Touch(recipe, now);

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return (was, tested, changed) switch
        {
            (false, true, _) => TestKitchenWrite.Marked,
            (true, false, _) => TestKitchenWrite.Cleared,
            (true, true, true) => TestKitchenWrite.Rewritten,
            _ => TestKitchenWrite.Unchanged,
        };
    }

    public async Task<LineWrite> ConfirmLineAsync(
        Guid recipeId, int version, Guid lineId, LineParse parse, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var recipe = await context.Recipes
            .Where(row => PublishableSources.Contains(row.Source))
            .SingleOrDefaultAsync(row => row.Id == recipeId, cancellationToken).ConfigureAwait(false);

        if (recipe is null || recipe.Version != version)
        {
            return LineWrite.Stale;
        }

        var line = await context.RecipeIngredientLines
            .SingleOrDefaultAsync(row => row.Id == lineId && row.RecipeId == recipeId, cancellationToken).ConfigureAwait(false);

        if (line is null)
        {
            return LineWrite.UnknownLine;
        }

        WriteParse(line, parse, now);
        Touch(recipe, now);

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return LineWrite.Written;
    }

    public async Task<List<RecipeIngredientLineRecord>> ListLinesToParseAsync(
        Guid? afterLineId, int take, CancellationToken cancellationToken)
    {
        var lines = context.RecipeIngredientLines.AsNoTracking().Where(line =>
            line.ParseStatus == null
            || line.ParseStatus == ParseStatuses.NeedsReview
            || (line.ParseStatus == ParseStatuses.Parsed && line.ParserVersion != ParseReasons.ParserVersion));

        if (afterLineId is { } after)
        {
            lines = lines.Where(line => line.Id.CompareTo(after) > 0);
        }

        var rows = await lines.OrderBy(line => line.Id).Take(take).ToListAsync(cancellationToken).ConfigureAwait(false);

        return [.. rows.Select(line => new RecipeIngredientLineRecord(line.Id, line.Text, ReadParse(line, new Dictionary<Guid, IngredientRef>())))];
    }

    public async Task<bool> WriteSweptParseAsync(
        Guid lineId, string text, LineParse parse, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var (kind, lowNumerator, lowDenominator, highNumerator, highDenominator) = QuantityColumns.Of(parse.Quantity);
        var reasons = parse.Reasons.Count == 0 ? null : string.Join(' ', parse.Reasons);

        var written = await context.RecipeIngredientLines
            .Where(line => line.Id == lineId && line.Text == text
                && (line.ParseStatus == null || line.ParseStatus != ParseStatuses.Confirmed))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(line => line.ParseStatus, parse.Status)
                    .SetProperty(line => line.ParseConfidence, parse.Confidence)
                    .SetProperty(line => line.ParseReasons, reasons)
                    .SetProperty(line => line.ParserVersion, parse.ParserVersion)
                    .SetProperty(line => line.ParsedAt, now)
                    .SetProperty(line => line.QuantityKind, kind)
                    .SetProperty(line => line.QuantityLowNumerator, lowNumerator)
                    .SetProperty(line => line.QuantityLowDenominator, lowDenominator)
                    .SetProperty(line => line.QuantityHighNumerator, highNumerator)
                    .SetProperty(line => line.QuantityHighDenominator, highDenominator)
                    .SetProperty(line => line.UnitKey, parse.UnitKey)
                    .SetProperty(line => line.UnitText, parse.UnitText)
                    .SetProperty(line => line.IngredientId, parse.IngredientId)
                    .SetProperty(line => line.Item, parse.Item)
                    .SetProperty(line => line.Preparation, parse.Preparation)
                    .SetProperty(line => line.IsOptional, parse.Optional),
                cancellationToken)
            .ConfigureAwait(false);

        return written == 1;
    }

    public async Task<List<LineReviewRecord>> ListForReviewAsync(
        (DateTimeOffset ParsedAt, Guid LineId)? after, int take, CancellationToken cancellationToken)
    {
        var lines = context.RecipeIngredientLines.AsNoTracking()
            .Where(line => line.ParseStatus == ParseStatuses.NeedsReview);

        // Oldest parse first: a line's id is no clock — SQL Server orders a uniqueidentifier by its last bytes — so the
        // time comes first and the id only breaks a tie between lines one save parsed together.
        if (after is { } cursor)
        {
            lines = lines.Where(line => line.ParsedAt > cursor.ParsedAt
                || (line.ParsedAt == cursor.ParsedAt && line.Id.CompareTo(cursor.LineId) > 0));
        }

        var rows = await (
                from line in lines
                join recipe in context.Recipes.AsNoTracking() on line.RecipeId equals recipe.Id

                // Staff never see an account's private copy (PC-136), so neither does its line.
                where PublishableSources.Contains(recipe.Source)
                orderby line.ParsedAt, line.Id
                select new { Line = line, recipe.Slug, recipe.Title, recipe.Version })
            .Take(take)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var ingredients = await IngredientDescriptions.DescribeAsync(
            context,
            [.. rows.Select(row => row.Line.IngredientId).OfType<Guid>().Distinct()],
            IngredientLineGrammar.Locale,
            cancellationToken).ConfigureAwait(false);

        return
        [
            .. rows.Select(row => new LineReviewRecord(
                row.Line.RecipeId, row.Slug, row.Title, row.Version, row.Line.Id, row.Line.Text, ReadParse(row.Line, ingredients)!)),
        ];
    }

    public async Task StageModeratorErasureAsync(Guid accountId, CancellationToken cancellationToken)
    {
        // The overrides stay — they are the recipes' — and lose whom they name (PC-152). The actions themselves
        // are the admin audit log's now, and its own erasure clears them (RP.3.1).
        foreach (var tag in await context.RecipeTagOverrides.Where(tag => tag.ModeratorAccountId == accountId)
            .ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            tag.ModeratorAccountId = null;
        }

    }

    public async Task<bool> SetTagOverrideAsync(
        Guid recipeId, int version, RecipeTagOverride? wanted, string tag, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var recipe = await context.Recipes
            .Where(row => PublishableSources.Contains(row.Source))
            .SingleOrDefaultAsync(row => row.Id == recipeId, cancellationToken).ConfigureAwait(false);

        if (recipe is null || recipe.Version != version)
        {
            return false;
        }

        var existing = await context.RecipeTagOverrides
            .SingleOrDefaultAsync(row => row.RecipeId == recipeId && row.Tag == tag, cancellationToken).ConfigureAwait(false);

        if (wanted is null)
        {
            if (existing is not null)
            {
                context.RecipeTagOverrides.Remove(existing);
            }
        }
        else if (existing is null)
        {
            context.RecipeTagOverrides.Add(wanted);
        }
        else
        {
            existing.State = wanted.State;
            existing.Reason = wanted.Reason;
            existing.LinesFingerprint = wanted.LinesFingerprint;
            existing.ModeratorAccountId = wanted.ModeratorAccountId;
            existing.SetAt = wanted.SetAt;
        }

        // The action itself is already in the admin audit log's rows, added by Business and committed by this save
        // (RP.3.1): one transaction holds the override and the record of it.
        Touch(recipe, now);

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }


    public async Task<int> StageAuthorErasureAsync(Guid accountId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var written = await context.Recipes
            .Where(recipe => recipe.AuthorAccountId == accountId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        foreach (var recipe in written)
        {
            // A private copy is the account's own, and so is a submission that was never published: a draft and a
            // submission are account-owned until moderation publishes them (`.claude/rules/tenancy.md`, "Data
            // zones"), and a draft nobody can read, submit or publish is not content the platform keeps (PC-308). A
            // community recipe that was once public stays and loses its byline, as every published recipe does: the
            // public page and moderation's record of it outlive the person.
            var theAccountsOwn = !RecipeSources.Publishable.Contains(recipe.Source, StringComparer.Ordinal)
                || (recipe.Source == RecipeSources.Community && recipe.PublishedAt is null);

            if (theAccountsOwn)
            {
                // Its step references first, because the step side of that table does not cascade in the database
                // (PC-118); everything else under the recipe does.
                await context.RecipeStepIngredientLines
                    .Where(reference => context.RecipeSteps.Any(step => step.Id == reference.StepId && step.RecipeId == recipe.Id))
                    .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

                context.Recipes.Remove(recipe);
                continue;
            }

            // The recipe stays, published or not; only who wrote it goes. Touched, so an editor holding the old
            // version reads again rather than saving a stale copy, and a cache sees that its byline changed.
            recipe.AuthorAccountId = null;
            Touch(recipe, now);
        }

        return written.Count;
    }

    public async Task<bool> MarkPublishedAsync(
        Guid recipeId, int version, DateTimeOffset publishedAt, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var recipe = await context.Recipes
            .SingleOrDefaultAsync(row => row.Id == recipeId, cancellationToken).ConfigureAwait(false);

        if (recipe is null || recipe.Version != version)
        {
            return false;
        }

        // The values Business decided, written as they are: which state a recipe may be published from, and whether
        // this is the publication that settles its date, are product rules and are not decided here
        // (.claude/rules/backend.md, "Repository and Gateway").
        recipe.Status = RecipeStatuses.Published;
        recipe.PublishedAt = publishedAt;
        recipe.UpdatedAt = now;
        recipe.Version++;

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> MarkModeratedAsync(
        Guid recipeId, int version, string status, DateTimeOffset? publishedAt, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var recipe = await context.Recipes
            .SingleOrDefaultAsync(row => row.Id == recipeId, cancellationToken).ConfigureAwait(false);

        if (recipe is null || recipe.Version != version)
        {
            return false;
        }

        // The values Business decided, written as they are: which state a decision puts a recipe in, and whether
        // this is the publication that settles its date, are product rules and are not decided here
        // (.claude/rules/backend.md, "Repository and Gateway").
        recipe.Status = status;
        if (publishedAt is { } published)
        {
            recipe.PublishedAt = published;
        }

        recipe.UpdatedAt = now;
        recipe.Version++;

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task ProjectPictureAsync(PictureUpdate update, CancellationToken cancellationToken)
    {
        var picture = update.Picture;

        var existing = await context.RecipePictures
            .Include(row => row.Renditions)
            .SingleOrDefaultAsync(row => row.AssetId == picture.AssetId, cancellationToken).ConfigureAwait(false);

        // Older than what the projection holds, or the same delivery again: nothing to apply
        // (.claude/rules/messaging.md, "Consuming"; ProjectionGuard is that rule).
        if (!ProjectionGuard.IsNewer(existing?.ObservedAt, update.OccurredAt))
        {
            return;
        }

        if (existing is null)
        {
            existing = new RecipePicture { AssetId = picture.AssetId };
            context.RecipePictures.Add(existing);
        }
        else
        {
            context.RecipePictureRenditions.RemoveRange(existing.Renditions);
        }

        existing.AssetVersionId = picture.AssetVersionId;
        existing.OwnerAccountId = update.OwnerAccountId;
        existing.Purpose = picture.Purpose;
        existing.Width = picture.Width;
        existing.Height = picture.Height;
        existing.AltText = picture.AltText;
        existing.RightsHolder = picture.RightsHolder;
        existing.Attribution = picture.Attribution;
        existing.ReadyAt = picture.ReadyAt;
        existing.ObservedAt = update.OccurredAt;

        foreach (var rendition in picture.Renditions)
        {
            context.RecipePictureRenditions.Add(new RecipePictureRendition
            {
                Id = rendition.Id,
                AssetId = picture.AssetId,
                Format = rendition.Format,
                MediaType = rendition.MediaType,
                Width = rendition.Width,
                Height = rendition.Height,
                ByteSize = rendition.ByteSize,
            });
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<bool> IsAccountErasedAsync(Guid accountId, CancellationToken cancellationToken) =>
        context.RecipeAccountErasures.AsNoTracking().AnyAsync(row => row.AccountId == accountId, cancellationToken);

    public async Task TombstoneAccountAsync(Guid accountId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await context.RecipeAccountErasures
            .AnyAsync(row => row.AccountId == accountId, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        context.RecipeAccountErasures.Add(new RecipeAccountErasure { AccountId = accountId, ErasedAt = now });
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Guid>> ListPictureIdsOfAsync(Guid accountId, CancellationToken cancellationToken) =>
        await context.RecipePictures.AsNoTracking()
            .Where(picture => picture.OwnerAccountId == accountId)
            .Select(picture => picture.AssetId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<int> ErasePicturesAsync(
        IReadOnlyList<Guid> assetIds, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (assetIds.Count == 0)
        {
            return 0;
        }

        // The recipes that showed them first, so no recipe is left naming a picture this schema no longer holds.
        // Media has deleted the bytes, so the alternative is a page with a broken photograph and a credit for
        // somebody who asked to be forgotten.
        var showing = await context.Recipes
            .Where(recipe => recipe.HeroPictureAssetId != null && assetIds.Contains(recipe.HeroPictureAssetId.Value))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        foreach (var recipe in showing)
        {
            recipe.HeroPictureAssetId = null;
            Touch(recipe, now);
        }

        // A step's photograph, by the same reasoning: the bytes are gone, so the step keeps its words and loses its
        // picture rather than pointing at nothing (PC-119).
        var steps = await context.RecipeSteps
            .Where(step => step.PictureAssetId != null && assetIds.Contains(step.PictureAssetId.Value))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        if (steps.Count > 0)
        {
            var recipeIds = steps.Select(step => step.RecipeId).Distinct().ToList();

            foreach (var step in steps)
            {
                step.PictureAssetId = null;
            }

            foreach (var recipe in await context.Recipes
                .Where(recipe => recipeIds.Contains(recipe.Id))
                .ToListAsync(cancellationToken).ConfigureAwait(false))
            {
                Touch(recipe, now);
            }
        }

        var galleryItems = await context.RecipeGalleryItems
            .Where(item => assetIds.Contains(item.AssetId))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        if (galleryItems.Count > 0)
        {
            context.RecipeGalleryItems.RemoveRange(galleryItems);

            var affected = await context.Recipes
                .Where(recipe => galleryItems.Select(item => item.RecipeId).Contains(recipe.Id))
                .ToListAsync(cancellationToken).ConfigureAwait(false);

            foreach (var recipe in affected)
            {
                Touch(recipe, now);
            }
        }

        var renditions = await context.RecipePictureRenditions
            .Where(rendition => assetIds.Contains(rendition.AssetId))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        context.RecipePictureRenditions.RemoveRange(renditions);

        var pictures = await context.RecipePictures
            .Where(picture => assetIds.Contains(picture.AssetId))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        context.RecipePictures.RemoveRange(pictures);

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return pictures.Count;
    }

    public Task<long?> AdvancePublicRevisionAsync(Guid recipeId, CancellationToken cancellationToken) =>
        AdvanceAsync(
            context.Recipes.Where(recipe => recipe.Id == recipeId && recipe.Status == RecipeStatuses.Published
                && PublishableSources.Contains(recipe.Source)),
            recipeId,
            cancellationToken);

    public Task<long?> AdvanceRevisionAsync(Guid recipeId, CancellationToken cancellationToken) =>
        AdvanceAsync(
            context.Recipes.Where(recipe => recipe.Id == recipeId && PublishableSources.Contains(recipe.Source)),
            recipeId,
            cancellationToken);

    /// <summary>
    /// Advances the public revision of whichever recipes <paramref name="rows"/> names, and reads the new one back;
    /// null when it named none.
    /// </summary>
    private async Task<long?> AdvanceAsync(
        IQueryable<Recipe> rows, Guid recipeId, CancellationToken cancellationToken)
    {
        var advanced = await rows
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(recipe => recipe.PublicRevision, recipe => recipe.PublicRevision + 1),
                cancellationToken)
            .ConfigureAwait(false);

        if (advanced == 0)
        {
            return null;
        }

        return await context.Recipes.AsNoTracking()
            .Where(recipe => recipe.Id == recipeId)
            .Select(recipe => recipe.PublicRevision)
            .SingleAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<List<Guid>> ListPublishedShowingAsync(
        IReadOnlyCollection<Guid> assetIds, CancellationToken cancellationToken) =>
        context.Recipes.AsNoTracking()
            .Where(recipe => recipe.Status == RecipeStatuses.Published && PublishableSources.Contains(recipe.Source)
                && recipe.HeroPictureAssetId != null && assetIds.Contains(recipe.HeroPictureAssetId.Value))
            .Select(recipe => recipe.Id)
            .ToListAsync(cancellationToken);

    public async Task<Guid?> RecipeOfLineAsync(Guid lineId, CancellationToken cancellationToken) =>
        await context.RecipeIngredientLines.AsNoTracking()
            .Where(line => line.Id == lineId)
            .Select(line => (Guid?)line.RecipeId)
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public async Task<List<(Guid Id, long Revision)>> ListPublishedRevisionsAsync(
        Guid? after, int take, CancellationToken cancellationToken)
    {
        var published = context.Recipes.AsNoTracking()
            .Where(recipe => recipe.Status == RecipeStatuses.Published && PublishableSources.Contains(recipe.Source));

        if (after is { } afterId)
        {
            published = published.Where(recipe => recipe.Id.CompareTo(afterId) > 0);
        }

        var rows = await published
            .OrderBy(recipe => recipe.Id)
            .Take(take)
            .Select(recipe => new { recipe.Id, recipe.PublicRevision })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return [.. rows.Select(row => (row.Id, row.PublicRevision))];
    }

    public Task<List<RecipeTagRefresh>> ListTagRefreshesAsync(int take, CancellationToken cancellationToken) =>
        context.RecipeTagRefreshes
            .OrderBy(refresh => refresh.QueuedAt)
            .ThenBy(refresh => refresh.IngredientId)
            .Take(take)
            .ToListAsync(cancellationToken);

    public Task<List<Guid>> ListPublishedUsingIngredientsAsync(
        IReadOnlyCollection<Guid> ingredientIds, Guid? after, int take, CancellationToken cancellationToken)
    {
        var wanted = ingredientIds.ToList();

        // Only a trusted parse names an ingredient publicly (PC-145), and only a trusted parse's ingredient reaches a
        // tag, so an unparsed line or one waiting for a person is not a recipe this change touches.
        var recipes = context.Recipes.AsNoTracking()
            .Where(recipe => recipe.Status == RecipeStatuses.Published && PublishableSources.Contains(recipe.Source)
                && context.RecipeIngredientLines.Any(line => line.RecipeId == recipe.Id
                    && line.IngredientId != null && wanted.Contains(line.IngredientId.Value)
                    && (line.ParseStatus == ParseStatuses.Parsed || line.ParseStatus == ParseStatuses.Confirmed)));

        if (after is { } afterId)
        {
            recipes = recipes.Where(recipe => recipe.Id.CompareTo(afterId) > 0);
        }

        return recipes
            .OrderBy(recipe => recipe.Id)
            .Take(take)
            .Select(recipe => recipe.Id)
            .ToListAsync(cancellationToken);
    }

    public Task<List<Guid>> ListNamingMergedTermsAsync(int take, CancellationToken cancellationToken)
    {
        // Only a term whose survivor has arrived: until it has there is nothing to move its recipes to, and the next
        // pass looks again.
        var merged = context.TaxonomyTerms.AsNoTracking()
            .Where(term => term.MergedIntoId != null && context.TaxonomyTerms.Any(survivor => survivor.Id == term.MergedIntoId))
            .Select(term => term.Id);

        return context.RecipeTaxonomyTerms.AsNoTracking()
            .Where(link => merged.Contains(link.TermId))
            .Select(link => link.RecipeId)
            .Union(context.RecipeAssistTagProposals.AsNoTracking()
                .Where(tag => merged.Contains(tag.TermId))
                .Select(tag => tag.RecipeId))
            .OrderBy(recipeId => recipeId)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task StageSurvivingTermsAsync(IReadOnlyCollection<Guid> recipeIds, CancellationToken cancellationToken)
    {
        var ids = recipeIds.ToList();
        var links = await context.RecipeTaxonomyTerms
            .Where(link => ids.Contains(link.RecipeId))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var proposals = await context.RecipeAssistTagProposals
            .Where(tag => ids.Contains(tag.RecipeId))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var named = links.Select(link => link.TermId).Concat(proposals.Select(tag => tag.TermId)).Distinct().ToList();
        var terms = await context.TaxonomyTerms.AsNoTracking()
            .Where(term => named.Contains(term.Id))
            .Select(term => new { term.Id, term.Facet, term.MergedIntoId })
            .ToDictionaryAsync(term => term.Id, cancellationToken).ConfigureAwait(false);

        var wanted = terms.Values.Select(term => term.MergedIntoId).OfType<Guid>().Distinct().ToList();
        var arrived = (await context.TaxonomyTerms.AsNoTracking()
                .Where(term => wanted.Contains(term.Id))
                .Select(term => term.Id)
                .ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToHashSet();

        Guid Standing(Guid termId) =>
            terms[termId].MergedIntoId is { } survivor && arrived.Contains(survivor) ? survivor : termId;

        foreach (var facet in links.GroupBy(link => (link.RecipeId, terms[link.TermId].Facet)))
        {
            // The survivor takes the earlier place of the two when the recipe had both: the first cuisine named is the
            // one the recipe is most, and merging two names for it does not make it less so. The rest close up.
            var after = facet.OrderBy(link => link.Position).ThenBy(link => link.TermId)
                .Select(link => Standing(link.TermId))
                .Distinct()
                .ToList();
            var held = facet.ToDictionary(link => link.TermId);

            for (var index = 0; index < after.Count; index++)
            {
                if (held.Remove(after[index], out var kept))
                {
                    kept.Position = index + 1;
                }
                else
                {
                    context.RecipeTaxonomyTerms.Add(new RecipeTaxonomyTerm
                    {
                        RecipeId = facet.Key.RecipeId,
                        TermId = after[index],
                        Position = index + 1,
                    });
                }
            }

            context.RecipeTaxonomyTerms.RemoveRange(held.Values);
        }

        // What a model has proposed and nobody has answered yet names terms too (RP.3.6). It goes on being a proposal;
        // it only stops naming a term that is gone.
        foreach (var proposal in proposals.GroupBy(tag => (tag.RecipeId, tag.Kind)))
        {
            var kept = proposal.Select(tag => tag.TermId).ToHashSet();
            foreach (var tag in proposal.Where(tag => Standing(tag.TermId) != tag.TermId))
            {
                context.RecipeAssistTagProposals.Remove(tag);
                if (kept.Add(Standing(tag.TermId)))
                {
                    context.RecipeAssistTagProposals.Add(new RecipeAssistTagProposal
                    {
                        RecipeId = tag.RecipeId,
                        Kind = tag.Kind,
                        TermId = Standing(tag.TermId),
                        Position = tag.Position,
                    });
                }
            }
        }
    }

    public Task<List<Guid>> ListIngredientAndMergedAsync(Guid ingredientId, CancellationToken cancellationToken) =>
        context.Ingredients.AsNoTracking()
            .Where(ingredient => ingredient.Id == ingredientId || ingredient.MergedIntoId == ingredientId)
            .Select(ingredient => ingredient.Id)
            .ToListAsync(cancellationToken);

    public void StageTagRefreshProgress(RecipeTagRefresh refresh, Guid? resumeAfter, bool finished)
    {
        ArgumentNullException.ThrowIfNull(refresh);

        if (finished)
        {
            context.RecipeTagRefreshes.Remove(refresh);
            return;
        }

        refresh.ResumeAfterRecipeId = resumeAfter;
    }

    public Task<AnalyticsIdCounts> TopViewedAsync(
        DateTimeOffset from, DateTimeOffset to, int top, int maxRows, CancellationToken cancellationToken) =>
        AnalyticsFunnel.TopIdsAsync(
            context, AnalyticsEventNames.RecipeViewed, RecipeViews.RecipeIdField, from, to, top, maxRows,
            cancellationToken);

    public Task<List<Guid>> ListPublishedAmongAsync(
        IReadOnlyCollection<Guid> recipeIds, CancellationToken cancellationToken)
    {
        var wanted = recipeIds.ToList();
        return context.Recipes.AsNoTracking()
            .Where(recipe => wanted.Contains(recipe.Id)
                && recipe.Status == RecipeStatuses.Published
                && PublishableSources.Contains(recipe.Source))
            .Select(recipe => recipe.Id)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Records that what a recipe shows has changed. The version moves too: an editor holding the old one is told
    /// to read again, and sees that the picture has gone, rather than saving it back.
    /// </summary>
    private static void Touch(Recipe recipe, DateTimeOffset now)
    {
        recipe.UpdatedAt = now;
        recipe.Version++;
    }

    /// <summary>
    /// Persists the slug transition Business decided: retires the recipe's current slug and makes
    /// <paramref name="slug"/> the one it is read by. The retired row stays for good, so the old URL keeps leading
    /// to the recipe (RC-01).
    /// </summary>
    /// <remarks>
    /// Whether this slug may be taken at all is Business's question, asked and answered before the write
    /// (<c>IsSlugTakenAsync</c> with this recipe excepted): taken by another recipe, ever, it is refused; its own
    /// former slug, it comes back. All this does is move the rows to match.
    /// </remarks>
    private async Task RenameAsync(
        Recipe recipe, string slug, DateTimeOffset now, bool keepFormerSlug, CancellationToken cancellationToken)
    {
        var current = await context.RecipeSlugs
            .SingleOrDefaultAsync(row => row.RecipeId == recipe.Id && row.IsCurrent, cancellationToken).ConfigureAwait(false);

        if (current is not null && keepFormerSlug)
        {
            current.IsCurrent = false;
            current.RetiredAt = now;
        }
        else if (current is not null)
        {
            // The slug was never reachable — a community draft's, following its title before the recipe was ever
            // published (PC-306) — so there is no link to keep working and the row goes. Uniqueness is over the rows
            // that exist, so an abandoned draft title becomes available again rather than being spent for good.
            context.RecipeSlugs.Remove(current);
        }

        // The recipe may be taking back a slug it had before, which is the one case a slug is reused: by the recipe
        // that owned it. Then the row exists and becomes current again rather than being inserted twice.
        var taking = await context.RecipeSlugs
            .SingleOrDefaultAsync(row => row.Slug == slug, cancellationToken).ConfigureAwait(false);

        if (taking is null)
        {
            context.RecipeSlugs.Add(new RecipeSlug
            {
                Slug = slug,
                RecipeId = recipe.Id,
                IsCurrent = true,
                CreatedAt = now,
            });
        }
        else
        {
            taking.IsCurrent = true;
            taking.RetiredAt = null;
        }

        recipe.Slug = slug;
    }

    /// <summary>
    /// Writes the ingredient groups the drafts name, in the order they were given, with the lines in each: one
    /// named by its id keeps that row and everything hanging from it, one without is inserted, and one the recipe
    /// has that no draft names is deleted with its lines (RC-03). The caller owns the transaction and the save.
    /// </summary>
    /// <remarks>
    /// The gallery beside it is rewritten wholesale, because a gallery row holds nothing but a position. A line
    /// does: a step references one, so a line's identity has to survive a rename, a reorder and a move to another
    /// group, and only the rows an editor really removed may go.
    /// </remarks>
    private async Task ApplyIngredientGroupsAsync(
        Guid recipeId,
        IReadOnlyList<RecipeIngredientGroupDraft> drafts,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var existingGroups = await context.RecipeIngredientGroups
            .Where(group => group.RecipeId == recipeId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var existingLines = await context.RecipeIngredientLines
            .Where(line => line.RecipeId == recipeId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var keptGroups = new HashSet<Guid>();
        var keptLines = new HashSet<Guid>();
        var groupPosition = 1;

        foreach (var draft in drafts)
        {
            var group = Group(context.RecipeIngredientGroups, existingGroups, draft.Id, recipeId, now);
            group.Name = draft.Name;
            group.Position = groupPosition++;
            keptGroups.Add(group.Id);

            var linePosition = 1;

            foreach (var lineDraft in draft.Lines)
            {
                RecipeIngredientLine line;

                if (lineDraft.Id is { } id)
                {
                    // Business checked this id against the recipe's own lines, and the recipe's version has been
                    // held since: the row is here, and if it is not, something wrote lines outside this seam.
                    line = existingLines.Single(row => row.Id == id);
                }
                else
                {
                    line = new RecipeIngredientLine { Id = Guid.CreateVersion7(now), RecipeId = recipeId, CreatedAt = now };
                    context.RecipeIngredientLines.Add(line);
                }

                line.IngredientGroupId = group.Id;
                line.Position = linePosition++;
                line.Text = lineDraft.Text;

                // A person's confirmation of a line whose text this save leaves alone is kept (PC-145), and a parse
                // that comes out as it was is not rewritten, so the line keeps its place in the review queue.
                if (lineDraft.Parse is { } parse && (lineDraft.Id is null || !SameParse(line, parse)))
                {
                    WriteParse(line, parse, now);
                }

                keptLines.Add(line.Id);
            }
        }

        var goneLines = existingLines.Where(line => !keptLines.Contains(line.Id)).ToList();

        if (goneLines.Count > 0)
        {
            // Every reference to a line that is going, taken off before the line is: the database would cascade it
            // anyway (PC-118), and doing it here means the rule holds whether or not the reference rows happen to be
            // tracked, and on every database the suite runs on.
            var goneIds = goneLines.Select(line => line.Id).ToList();

            context.RecipeStepIngredientLines.RemoveRange(
                await context.RecipeStepIngredientLines
                    .Where(reference => goneIds.Contains(reference.IngredientLineId))
                    .ToListAsync(cancellationToken).ConfigureAwait(false));

            context.RecipeIngredientLines.RemoveRange(goneLines);
        }

        context.RecipeIngredientGroups.RemoveRange(existingGroups.Where(group => !keptGroups.Contains(group.Id)));
    }

    /// <summary>
    /// The same for the step groups and the steps in them, with each step's references rewritten to what the draft
    /// names — which Business has already held to lines this save keeps (PC-118).
    /// </summary>
    private async Task ApplyStepGroupsAsync(
        Guid recipeId,
        IReadOnlyList<RecipeStepGroupDraft> drafts,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var existingGroups = await context.RecipeStepGroups
            .Where(group => group.RecipeId == recipeId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var existingSteps = await context.RecipeSteps
            .Include(step => step.IngredientLines)
            .Where(step => step.RecipeId == recipeId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var keptGroups = new HashSet<Guid>();
        var keptSteps = new HashSet<Guid>();
        var groupPosition = 1;

        foreach (var draft in drafts)
        {
            var group = Group(context.RecipeStepGroups, existingGroups, draft.Id, recipeId, now);
            group.Name = draft.Name;
            group.Position = groupPosition++;
            keptGroups.Add(group.Id);

            var stepPosition = 1;

            foreach (var stepDraft in draft.Steps)
            {
                RecipeStep step;

                if (stepDraft.Id is { } id)
                {
                    step = existingSteps.Single(row => row.Id == id);

                    // Rewritten rather than merged: a reference row holds nothing but the pair and its place, so
                    // there is no identity in one to keep, and the draft is the whole set the step now uses.
                    context.RecipeStepIngredientLines.RemoveRange(step.IngredientLines);
                }
                else
                {
                    step = new RecipeStep { Id = Guid.CreateVersion7(now), RecipeId = recipeId, CreatedAt = now };
                    context.RecipeSteps.Add(step);
                }

                step.StepGroupId = group.Id;
                step.Position = stepPosition++;
                step.Text = stepDraft.Text;
                step.PictureAssetId = stepDraft.PictureAssetId;
                step.TimerSeconds = stepDraft.TimerSeconds;
                keptSteps.Add(step.Id);

                var referencePosition = 1;

                foreach (var lineId in stepDraft.IngredientLineIds)
                {
                    context.RecipeStepIngredientLines.Add(new RecipeStepIngredientLine
                    {
                        StepId = step.Id,
                        IngredientLineId = lineId,
                        Position = referencePosition++,
                    });
                }
            }
        }

        var goneSteps = existingSteps.Where(step => !keptSteps.Contains(step.Id)).ToList();

        // A deleted step's references go with it explicitly: the database's own cascade into the reference table
        // comes from the line's side, so this side is EF's to do (PC-118).
        context.RecipeStepIngredientLines.RemoveRange(goneSteps.SelectMany(step => step.IngredientLines));
        context.RecipeSteps.RemoveRange(goneSteps);

        context.RecipeStepGroups.RemoveRange(existingGroups.Where(group => !keptGroups.Contains(group.Id)));
    }

    /// <summary>
    /// The group a draft names — the row the recipe already has, or a new one — without touching its name or its
    /// position, which the caller writes.
    /// </summary>
    private static TGroup Group<TGroup>(
        DbSet<TGroup> groups, List<TGroup> existing, Guid? id, Guid recipeId, DateTimeOffset now)
        where TGroup : RecipeGroup, new()
    {
        if (id is { } value)
        {
            // Business checked this id against the recipe's own groups, and the recipe's version has been held
            // since: the row is here, and if it is not, something wrote groups outside this seam.
            return existing.Single(row => row.Id == value);
        }

        var group = new TGroup { Id = Guid.CreateVersion7(now), RecipeId = recipeId, CreatedAt = now };
        groups.Add(group);
        return group;
    }

    private void AddIngredientGroups(
        Guid recipeId, IReadOnlyList<RecipeIngredientGroupDraft> drafts, DateTimeOffset now)
    {
        var groupPosition = 1;

        foreach (var draft in drafts)
        {
            var groupId = Guid.CreateVersion7(now);

            context.RecipeIngredientGroups.Add(new RecipeIngredientGroup
            {
                Id = groupId,
                RecipeId = recipeId,
                Name = draft.Name,
                Position = groupPosition++,
                CreatedAt = now,
            });

            var linePosition = 1;

            foreach (var line in draft.Lines)
            {
                var row = new RecipeIngredientLine
                {
                    Id = Guid.CreateVersion7(now),
                    RecipeId = recipeId,
                    IngredientGroupId = groupId,
                    Position = linePosition++,
                    Text = line.Text,
                    CreatedAt = now,
                };

                if (line.Parse is { } parse)
                {
                    WriteParse(row, parse, now);
                }

                context.RecipeIngredientLines.Add(row);
            }
        }
    }

    private void AddStepGroups(Guid recipeId, IReadOnlyList<RecipeStepGroupDraft> drafts, DateTimeOffset now)
    {
        var groupPosition = 1;

        foreach (var draft in drafts)
        {
            var groupId = Guid.CreateVersion7(now);

            context.RecipeStepGroups.Add(new RecipeStepGroup
            {
                Id = groupId,
                RecipeId = recipeId,
                Name = draft.Name,
                Position = groupPosition++,
                CreatedAt = now,
            });

            var stepPosition = 1;

            foreach (var step in draft.Steps)
            {
                context.RecipeSteps.Add(new RecipeStep
                {
                    Id = Guid.CreateVersion7(now),
                    RecipeId = recipeId,
                    StepGroupId = groupId,
                    Position = stepPosition++,
                    Text = step.Text,
                    PictureAssetId = step.PictureAssetId,
                    TimerSeconds = step.TimerSeconds,
                    CreatedAt = now,
                });

                // A step created with the recipe references no line: there is no line with an id yet for it to
                // name, and Business refuses one that tries (PC-120).
            }
        }
    }

    private void AddGallery(Guid recipeId, IReadOnlyList<Guid> assetIds, DateTimeOffset now)
    {
        var position = 1;

        foreach (var assetId in assetIds)
        {
            context.RecipeGalleryItems.Add(new RecipeGalleryItem
            {
                Id = Guid.CreateVersion7(now),
                RecipeId = recipeId,
                AssetId = assetId,
                Position = position++,
                CreatedAt = now,
            });
        }
    }

    /// <summary>
    /// Makes the recipe's terms exactly <paramref name="drafts"/> (PC-131): a term it keeps keeps its row and takes
    /// its new place, one it drops is removed, one it gains is added. Updated in place rather than deleted and added
    /// again, so a save that changes nothing writes nothing.
    /// </summary>
    private async Task ApplyTermsAsync(Guid recipeId, IReadOnlyList<RecipeTermDraft> drafts, CancellationToken cancellationToken)
    {
        var current = await context.RecipeTaxonomyTerms
            .Where(link => link.RecipeId == recipeId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var wanted = drafts.ToDictionary(draft => draft.TermId);

        foreach (var link in current)
        {
            if (wanted.Remove(link.TermId, out var draft))
            {
                link.Position = draft.Position;
            }
            else
            {
                context.RecipeTaxonomyTerms.Remove(link);
            }
        }

        foreach (var draft in wanted.Values)
        {
            context.RecipeTaxonomyTerms.Add(new RecipeTaxonomyTerm { RecipeId = recipeId, TermId = draft.TermId, Position = draft.Position });
        }
    }

    /// <summary>
    /// The times, yield and difficulty Business checked, every one written whether or not it is null: a save
    /// replaces them, so one left out is cleared (PC-126). There is no total to write (PC-122).
    /// </summary>
    private static void WriteFacts(Recipe recipe, RecipeFacts facts)
    {
        recipe.PrepMinutes = facts.PrepMinutes;
        recipe.CookMinutes = facts.CookMinutes;
        recipe.RestMinutes = facts.RestMinutes;
        recipe.YieldText = facts.YieldText;
        recipe.Servings = facts.Servings;
        recipe.Difficulty = facts.Difficulty;
        (recipe.YieldBatchKind, recipe.YieldBatchLowNumerator, recipe.YieldBatchLowDenominator, recipe.YieldBatchHighNumerator, recipe.YieldBatchHighDenominator) =
            QuantityColumns.Of(facts.Batch?.Quantity);
        recipe.YieldBatchUnitKey = facts.Batch?.UnitKey;
        recipe.YieldBatchUnitText = facts.Batch?.UnitText;
    }

    /// <summary>The batch a recipe's columns hold, or null.</summary>
    private static YieldBatch? ReadBatch(Recipe recipe) =>
        QuantityColumns.Read(
                recipe.YieldBatchKind,
                recipe.YieldBatchLowNumerator,
                recipe.YieldBatchLowDenominator,
                recipe.YieldBatchHighNumerator,
                recipe.YieldBatchHighDenominator) is { } quantity
            ? new YieldBatch(quantity, recipe.YieldBatchUnitKey, recipe.YieldBatchUnitText)
            : null;

    /// <summary>
    /// One recipe with its slugs, its gallery and the projected facts of every picture it shows. The <c>where</c>
    /// the caller supplied is what decides which recipes may be read, so there is exactly one shape of this query.
    /// </summary>
    private async Task<RecipeRecord?> RecipeAsync(IQueryable<Recipe> recipes, CancellationToken cancellationToken)
    {
        var recipe = await recipes.SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (recipe is null)
        {
            return null;
        }

        var retired = await context.RecipeSlugs.AsNoTracking()
            .Where(row => row.RecipeId == recipe.Id && !row.IsCurrent)
            .OrderByDescending(row => row.RetiredAt)
            .Select(row => row.Slug)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var gallery = await context.RecipeGalleryItems.AsNoTracking()
            .Where(item => item.RecipeId == recipe.Id)
            .OrderBy(item => item.Position)
            .Select(item => item.AssetId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        // Always by position, in every kind and on every path: the order a recipe's groups, lines and steps are
        // read in is the one its editor put them in, and nothing else decides it (RC-03, RC-04).
        var ingredientGroups = await IngredientGroupsAsync(recipe.Id, cancellationToken).ConfigureAwait(false);
        var stepGroups = await StepGroupsAsync(recipe.Id, cancellationToken).ConfigureAwait(false);

        var wanted = gallery.ToList();
        if (recipe.HeroPictureAssetId is { } hero)
        {
            wanted.Add(hero);
        }

        // A step's photograph is drawn from the same projection as the recipe's own, so it is fetched in the same
        // query rather than one per step.
        wanted.AddRange(stepGroups
            .SelectMany(group => group.Steps)
            .Select(step => step.PictureAssetId)
            .OfType<Guid>());

        var pictures = await PicturesAsync(wanted, cancellationToken).ConfigureAwait(false);
        var terms = await TermsAsync(recipe.Id, cancellationToken).ConfigureAwait(false);

        return new RecipeRecord(
            recipe.Id,
            recipe.Slug,
            retired,
            recipe.Title,
            recipe.Summary,
            recipe.Status,
            recipe.Version,
            new RecipeFacts(
                recipe.PrepMinutes,
                recipe.CookMinutes,
                recipe.RestMinutes,
                recipe.YieldText,
                recipe.Servings,
                recipe.Difficulty,
                ReadBatch(recipe)),
            recipe.HeroPictureAssetId is { } id && pictures.TryGetValue(id, out var heroPicture) ? heroPicture : null,

            // A picture the projection has not caught up with yet is left out rather than returned half-drawn: the
            // page shows the recipe without it, and the next read has it (.claude/rules/services.md, "Consistency").
            [.. gallery.Select(assetId => pictures.TryGetValue(assetId, out var picture) ? picture : null).OfType<PictureRecord>()],
            ingredientGroups,
            [.. stepGroups.Select(group => new RecipeStepGroupRecord(
                group.Id,
                group.Name,
                [.. group.Steps.Select(step => new RecipeStepRecord(
                    step.Id,
                    step.Text,
                    step.PictureAssetId is { } assetId && pictures.TryGetValue(assetId, out var stepPicture)
                        ? stepPicture
                        : null,
                    step.TimerSeconds,
                    step.IngredientLineIds))]))],
            terms,
            recipe.AuthorAccountId,
            recipe.Source,
            recipe.TestedAt,
            recipe.TesterNotes,
            recipe.CreatedAt,
            recipe.UpdatedAt,
            recipe.PublishedAt,
            await IngredientDescriptions.FactsAsync(
                context,
                [.. ingredientGroups.SelectMany(group => group.Lines).Select(line => line.Parse?.Parse.IngredientId).OfType<Guid>().Distinct()],
                cancellationToken).ConfigureAwait(false),
            await context.RecipeTagOverrides.AsNoTracking()
                .Where(tag => tag.RecipeId == recipe.Id)
                .Select(tag => new TagOverrideRecord(tag.Tag, tag.State, tag.Reason, tag.LinesFingerprint, tag.ModeratorAccountId, tag.SetAt))
                .ToListAsync(cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// One recipe's taxonomy terms in every state, by facet and then position, each with its words in the default
    /// locale — the one the recipe pages serve until a locale is chosen per request (NF-12).
    /// </summary>
    private async Task<List<RecipeTermRecord>> TermsAsync(Guid recipeId, CancellationToken cancellationToken)
    {
        var rows = await (
                from link in context.RecipeTaxonomyTerms.AsNoTracking()
                where link.RecipeId == recipeId
                join term in context.TaxonomyTerms.AsNoTracking() on link.TermId equals term.Id
                orderby term.Facet, link.Position
                select new
                {
                    term.Id,
                    term.Facet,
                    term.Key,
                    term.State,
                    link.Position,
                    Name = term.Names
                        .Where(name => name.Locale == TaxonomyLocales.Default)
                        .Select(name => name.Name)
                        .FirstOrDefault(),
                })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        // Catalog refuses a term without its default locale's words, so the key stands in only for a row written
        // around that rule — never an empty chip.
        return [.. rows.Select(row => new RecipeTermRecord(row.Id, row.Facet, row.Key, row.Name ?? row.Key, row.State, row.Position))];
    }

    /// <summary>
    /// One recipe's ingredient groups with the lines in each, both in position order, each line with its parse and
    /// the ingredient it names described from the projection in one more query.
    /// </summary>
    private async Task<List<RecipeIngredientGroupRecord>> IngredientGroupsAsync(
        Guid recipeId, CancellationToken cancellationToken)
    {
        var groups = await context.RecipeIngredientGroups.AsNoTracking()
            .Where(group => group.RecipeId == recipeId)
            .OrderBy(group => group.Position)
            .Select(group => new { group.Id, group.Name })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var lines = await context.RecipeIngredientLines.AsNoTracking()
            .Where(line => line.RecipeId == recipeId)
            .OrderBy(line => line.Position)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var ingredients = await IngredientDescriptions.DescribeAsync(
            context,
            [.. lines.Select(line => line.IngredientId).OfType<Guid>().Distinct()],
            IngredientLineGrammar.Locale,
            cancellationToken).ConfigureAwait(false);

        var byGroup = lines.ToLookup(line => line.IngredientGroupId);

        return
        [
            .. groups.Select(group => new RecipeIngredientGroupRecord(
                group.Id,
                group.Name,
                [.. byGroup[group.Id].Select(line => new RecipeIngredientLineRecord(line.Id, line.Text, ReadParse(line, ingredients)))])),
        ];
    }

    /// <summary>The parse a line's columns hold, or null for a line no save has parsed yet.</summary>
    internal static LineParseRecord? ReadParse(RecipeIngredientLine line, IReadOnlyDictionary<Guid, IngredientRef> ingredients)
    {
        if (line.ParseStatus is null)
        {
            return null;
        }

        var parse = new LineParse(
            line.ParseStatus,
            line.ParseConfidence ?? 0,
            line.ParseReasons is { Length: > 0 } reasons ? reasons.Split(' ', StringSplitOptions.RemoveEmptyEntries) : [],
            QuantityColumns.Read(
                line.QuantityKind, line.QuantityLowNumerator, line.QuantityLowDenominator, line.QuantityHighNumerator, line.QuantityHighDenominator),
            line.UnitKey,
            line.UnitText,
            line.IngredientId,
            line.Item,
            line.Preparation,
            line.IsOptional,
            line.ParserVersion);

        return new LineParseRecord(
            parse,
            line.IngredientId is { } id && ingredients.TryGetValue(id, out var ingredient) ? ingredient : null,
            line.ParsedAt);
    }

    /// <summary>Whether the line's columns already hold <paramref name="parse"/>, whenever it was made.</summary>
    internal static bool SameParse(RecipeIngredientLine line, LineParse parse)
    {
        var (kind, lowNumerator, lowDenominator, highNumerator, highDenominator) = QuantityColumns.Of(parse.Quantity);

        return line.ParseStatus == parse.Status
            && line.ParseConfidence == parse.Confidence
            && line.ParseReasons == (parse.Reasons.Count == 0 ? null : string.Join(' ', parse.Reasons))
            && line.ParserVersion == parse.ParserVersion
            && line.QuantityKind == kind
            && line.QuantityLowNumerator == lowNumerator
            && line.QuantityLowDenominator == lowDenominator
            && line.QuantityHighNumerator == highNumerator
            && line.QuantityHighDenominator == highDenominator
            && line.UnitKey == parse.UnitKey
            && line.UnitText == parse.UnitText
            && line.IngredientId == parse.IngredientId
            && line.Item == parse.Item
            && line.Preparation == parse.Preparation
            && line.IsOptional == parse.Optional;
    }

    /// <summary>Writes a parse onto a line's columns: the parser's or a person's, replacing whatever was there.</summary>
    internal static void WriteParse(RecipeIngredientLine line, LineParse parse, DateTimeOffset now)
    {
        line.ParseStatus = parse.Status;
        line.ParseConfidence = parse.Confidence;
        line.ParseReasons = parse.Reasons.Count == 0 ? null : string.Join(' ', parse.Reasons);
        line.ParserVersion = parse.ParserVersion;
        line.ParsedAt = now;
        (line.QuantityKind, line.QuantityLowNumerator, line.QuantityLowDenominator, line.QuantityHighNumerator, line.QuantityHighDenominator) =
            QuantityColumns.Of(parse.Quantity);
        line.UnitKey = parse.UnitKey;
        line.UnitText = parse.UnitText;
        line.IngredientId = parse.IngredientId;
        line.Item = parse.Item;
        line.Preparation = parse.Preparation;
        line.IsOptional = parse.Optional;
    }

    /// <summary>
    /// One recipe's step groups with the steps in each, both in position order, and each step's references in the
    /// order the editor named them.
    /// </summary>
    /// <remarks>
    /// The asset id rather than the picture: the projected facts of every picture a recipe shows are fetched in one
    /// query, after this, so the caller resolves them.
    /// </remarks>
    private async Task<List<StepGroupRows>> StepGroupsAsync(Guid recipeId, CancellationToken cancellationToken) =>
        await context.RecipeStepGroups.AsNoTracking()
            .Where(group => group.RecipeId == recipeId)
            .OrderBy(group => group.Position)
            .Select(group => new StepGroupRows(
                group.Id,
                group.Name,
                group.Steps
                    .OrderBy(step => step.Position)
                    .Select(step => new StepRow(
                        step.Id,
                        step.Text,
                        step.PictureAssetId,
                        step.TimerSeconds,
                        step.IngredientLines
                            .OrderBy(reference => reference.Position)
                            .Select(reference => reference.IngredientLineId)
                            .ToList()))
                    .ToList()))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// One step group's rows as the query reads them, before the pictures are resolved: a step carries the asset
    /// it names, and the caller turns that into the projected facts a page draws (PC-100).
    /// </summary>
    private sealed record StepGroupRows(Guid Id, string? Name, List<StepRow> Steps);

    /// <summary>One step's row, with the ids of the lines it uses in the order the editor named them.</summary>
    private sealed record StepRow(
        Guid Id, string Text, Guid? PictureAssetId, int? TimerSeconds, List<Guid> IngredientLineIds);

    private async Task<IReadOnlyDictionary<Guid, PictureRecord>> PicturesAsync(
        IReadOnlyList<Guid> assetIds, CancellationToken cancellationToken) =>
        await ProjectedPictures.LoadAsync(context, assetIds, cancellationToken).ConfigureAwait(false);
}

/// <summary>How a write to one ingredient line ended.</summary>
internal enum LineWrite
{
    /// <summary>Written, and the recipe's version moved on.</summary>
    Written,

    /// <summary>The recipe has gone or moved on since it was read. Nothing was written.</summary>
    Stale,

    /// <summary>The recipe has no line with that id. Nothing was written.</summary>
    UnknownLine,
}

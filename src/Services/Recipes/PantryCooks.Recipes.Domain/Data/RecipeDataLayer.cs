using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Persistence.Audit;
using PantryCooks.BuildingBlocks.Persistence.Outbox;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain.Managers.Ingredients;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Domain.Managers.Pictures;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Domain.Managers.Tags;
using PantryCooks.Recipes.Domain.Managers.Taxonomy;
using PantryCooks.Recipes.Domain.Managers.Views;

namespace PantryCooks.Recipes.Domain.Data;

/// <summary>
/// Recipes' complete persistence operations, and the transactions around them
/// (<c>.claude/rules/backend.md</c>, "Validation and transactions").
/// </summary>
internal interface IRecipeDataLayer
{
    Task<SlugOwner?> FindSlugAsync(string slug, CancellationToken cancellationToken);

    /// <summary>
    /// The latest change on each page of the sitemap, first page to last, for pages of <paramref name="pageSize"/>
    /// recipes; empty when the sitemap lists none (RP.1.12).
    /// </summary>
    Task<IReadOnlyList<DateTimeOffset>> ListSitemapPagesAsync(int pageSize, CancellationToken cancellationToken);

    /// <summary>The recipes on page <paramref name="page"/> (from 1) of the sitemap, in publication order.</summary>
    Task<List<RecipeSitemapRow>> ListSitemapPageAsync(int page, int pageSize, CancellationToken cancellationToken);

    Task<RecipeRecord?> FindPublishedBySlugAsync(string slug, CancellationToken cancellationToken);

    Task<RecipeRecord?> FindPublishedByIdAsync(Guid recipeId, CancellationToken cancellationToken);

    Task<RecipeRecord?> FindForEditorAsync(Guid recipeId, CancellationToken cancellationToken);

    Task<List<RecipeSummaryRecord>> ListForEditorAsync(
        string? status, string? query, string? cursor, int take, CancellationToken cancellationToken);

    Task<bool> IsSlugTakenAsync(string slug, Guid? exceptRecipeId, CancellationToken cancellationToken);

    /// <summary>What Media published each of <paramref name="assetIds"/> as; an unknown id is absent.</summary>
    Task<Dictionary<Guid, string>> PurposesOfAsync(IReadOnlyList<Guid> assetIds, CancellationToken cancellationToken);

    /// <summary>Which account uploaded each of <paramref name="assetIds"/> (RP.3.5, PC-310).</summary>
    Task<Dictionary<Guid, Guid>> OwnersOfAsync(IReadOnlyList<Guid> assetIds, CancellationToken cancellationToken);

    /// <summary>How a page names each of <paramref name="ingredientIds"/> (RP.3.5's preview).</summary>
    Task<Dictionary<Guid, IngredientRef>> DescribeIngredientsAsync(
        IReadOnlyCollection<Guid> ingredientIds, CancellationToken cancellationToken);

    /// <summary>The projected taxonomy terms the (facet, key) pairs name, in any state; one with none is absent.</summary>
    Task<IReadOnlyList<ProjectedTermRecord>> FindTermsAsync(
        IReadOnlyCollection<(string Facet, string Key)> keys, CancellationToken cancellationToken);

    /// <summary>
    /// Every projected ingredient each word form means, in the parser's locale, with its state (RP.1.8): what one save's
    /// lines are matched against, in one query.
    /// </summary>
    Task<Dictionary<string, IReadOnlyList<WordHit>>> FindIngredientWordsAsync(
        IReadOnlyCollection<string> forms, CancellationToken cancellationToken);

    /// <summary>The projected ingredient a key names, in any state, or null.</summary>
    Task<(Guid Id, string State)?> FindIngredientByKeyAsync(string key, CancellationToken cancellationToken);

    /// <summary>Writes a person's reading of one line Business checked, from the version they read (PC-145).</summary>
    Task<LineWrite> ConfirmLineAsync(
        Guid recipeId, int version, Guid lineId, LineParse parse, AdminAuditEntryDraft audit, CancellationToken cancellationToken);

    /// <summary>Sets or clears one tag's override, from the version read (RP.1.9), and records the action (RP.3.1).</summary>
    Task<bool> SetTagOverrideAsync(
        Guid recipeId, int version, RecipeTagOverride? wanted, string tag, AdminAuditEntryDraft audit, CancellationToken cancellationToken);


    /// <summary>Lines the sweep should parse again, in id order after a line (PC-145).</summary>
    Task<List<RecipeIngredientLineRecord>> ListLinesToParseAsync(Guid? afterLineId, int take, CancellationToken cancellationToken);

    /// <summary>Writes one swept parse, only onto the text it was made from and never over a confirmation.</summary>
    Task<bool> WriteSweptParseAsync(Guid lineId, string text, LineParse parse, CancellationToken cancellationToken);

    /// <summary>The review queue, oldest parse first, after a cursor; one more than asked for (PC-145).</summary>
    Task<List<LineReviewRecord>> ListForReviewAsync(
        (DateTimeOffset ParsedAt, Guid LineId)? after, int take, CancellationToken cancellationToken);

    /// <summary>
    /// Writes a new draft recipe with its first slug and its gallery, in one transaction. False when the slug was
    /// taken between the check and the write — two editors choosing one slug at once.
    /// </summary>
    Task<bool> CreateAsync(
        Guid recipeId, RecipeContent content, string slug, RecipeOrigin origin, AdminAuditEntryDraft? audit,
        CancellationToken cancellationToken);

    /// <summary>
    /// Saves the recipe, renaming it when the slug differs, in one transaction. <see cref="SaveOutcome.SlugTaken"/>
    /// when the slug went to another recipe between the check and the write.
    /// </summary>
    Task<SaveOutcome> SaveAsync(
        Guid recipeId, RecipeContent content, int version, AdminAuditEntryDraft? audit, CancellationToken cancellationToken,
        bool keepFormerSlug = true);

    /// <summary>
    /// One of an account's own community submissions, in any state (RP.3.5). Null for a recipe it did not write.
    /// </summary>
    Task<RecipeRecord?> FindForAuthorAsync(Guid recipeId, Guid accountId, CancellationToken cancellationToken);

    /// <summary>An account's own submissions, newest started first; one more than asked for.</summary>
    Task<List<RecipeSummaryRecord>> ListForAuthorAsync(
        Guid accountId, (DateTimeOffset CreatedAt, Guid Id)? cursor, int take, CancellationToken cancellationToken);

    /// <summary>
    /// What the account has left to submit (PC-307): its open drafts, what it has sent since
    /// <paramref name="since"/>, and when the oldest of those sends happened — all counted from its own rows.
    /// </summary>
    Task<(int OpenDrafts, int SentSince, DateTimeOffset? OldestSend)> CountSubmissionsAsync(
        Guid accountId, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>
    /// Sends the recipe for moderation from the version its author read: its state, the record of the send and
    /// <c>Recipes.RecipeSubmitted.v1</c> in the outbox, all in one transaction (<c>.claude/rules/messaging.md</c>).
    /// False, having written nothing, when the recipe has gone or has moved on.
    /// </summary>
    Task<bool> SubmitAsync(
        Guid recipeId, int version, Guid accountId, string title, CancellationToken cancellationToken);

    /// <summary>Writes the publication Business decided, from the version the editor read.</summary>
    Task<bool> MarkPublishedAsync(
        Guid recipeId, int version, DateTimeOffset publishedAt, AdminAuditEntryDraft audit, CancellationToken cancellationToken);

    /// <summary>
    /// Writes what a moderator's decision does to the recipe (RP.3.2), from the version that was judged, with the
    /// audit row and the event in the same transaction: a publication stages
    /// <c>Recipes.RecipeVersionPublished.v1</c>, and a recipe leaving the public stages
    /// <c>Recipes.RecipeHidden.v1</c>, so a consumer is told whichever way it went.
    /// </summary>
    Task<bool> ApplyModerationAsync(
        Guid recipeId, int version, string status, DateTimeOffset? publishedAt, bool leavingThePublic,
        AdminAuditEntryDraft audit, CancellationToken cancellationToken);

    /// <summary>Writes the test kitchen's verdict Business decided, from the version the tester read.</summary>
    /// <summary>
    /// Applies the test kitchen's verdict (ED-01, RP.4.2): the mark, the date and the notes, with its audit row and
    /// the recipe's publication restaged — <b>both only where what a reader sees actually changed</b>, which the
    /// write itself decides from the row it loads. A verdict that only moves the revision is not something that
    /// happened to the recipe: it is not audited, and no consumer is told a badge changed that did not.
    /// </summary>
    /// <param name="audit">
    /// What to record, given what the row said before the write. The words and the action are the Business's; which
    /// of them holds is the transaction's to see, because a reading taken before it could describe a state another
    /// verdict has since left.
    /// </param>
    Task<TestKitchenWrite> ApplyTestKitchenAsync(
        Guid recipeId, long revision, DateTimeOffset? testedAt, string? notes,
        Func<TestKitchenWrite, AdminAuditEntryDraft> audit, CancellationToken cancellationToken);

    /// <summary>
    /// Applies Media's facts about one ready picture to the projection. False, having written nothing, when the
    /// account's pictures have been erased (PC-101).
    /// </summary>
    Task<bool> ProjectPictureAsync(PictureUpdate update, CancellationToken cancellationToken);

    /// <summary>A page of published recipes, in id order after <paramref name="after"/>, each with its revision (PC-179).</summary>
    Task<(List<(RecipeRecord Recipe, long Revision)> Recipes, int IdsRead, Guid? LastIdRead)> ListPublishedAsync(
        Guid? after, int take, CancellationToken cancellationToken);

    /// <summary>
    /// Erases everything Recipes holds about an account — the projected pictures, and their place on the recipes
    /// that showed them, and its name as the author of the recipes it wrote (PC-137) — and publishes Recipes' answer
    /// to Identity in the rows' own transaction.
    /// </summary>
    /// <returns>How many pictures were erased.</returns>
    Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>
    /// Rewrites one page of the recipes that name a merged taxonomy term to name its survivor (AD-04, RP.4.5), and
    /// publishes the published ones again, in one transaction. How many it rewrote: fewer than
    /// <paramref name="take"/> when there are no more.
    /// </summary>
    Task<int> RewriteMergedTermsPageAsync(int take, CancellationToken cancellationToken);

    /// <summary>
    /// One page of one queued tag refresh (RP.1.16, PC-197): the oldest ingredient whose Catalog allergen or diet
    /// answers changed, and the next <paramref name="take"/> of its published recipes, re-published so a consumer's
    /// copy says what the answers now say. The place reached, or the row's removal when the pass has finished, is
    /// written in the same transaction as the events.
    /// </summary>
    /// <returns>How many recipes were re-published, and whether anything is left queued.</returns>
    Task<(int Published, bool More)> RefreshTagsPageAsync(int take, CancellationToken cancellationToken);

    /// <summary>
    /// Counts Recipes' own <c>recipe_viewed</c> rows over the window <see cref="RecipeViewRankingOptions"/> sets and
    /// writes the leaderboard to the outbox as <see cref="RecipeViewsRankedV1"/> (RP.1.17, PC-202).
    /// </summary>
    /// <remarks>
    /// The count and the write are one transaction: a pass that fails writes no event, and the next one counts the
    /// same window again. A window nobody viewed writes nothing — an empty snapshot would ask a consumer to throw
    /// away a leaderboard it has for one that says nothing.
    /// </remarks>
    /// <returns>How many recipes the snapshot named, or 0 when none was published.</returns>
    Task<int> PublishViewRankingAsync(CancellationToken cancellationToken);
}

/// <summary>How a write that inserts a slug ended.</summary>
internal enum SlugWrite
{
    /// <summary>Written.</summary>
    Written,

    /// <summary>The write itself answered no, for its own reason.</summary>
    Refused,

    /// <summary>The slug's unique key refused it: another write took the slug at the same instant.</summary>
    Collided,
}

/// <summary>What one save ended in.</summary>
internal enum SaveOutcome
{
    /// <summary>Written.</summary>
    Saved,

    /// <summary>There is no such recipe.</summary>
    Unknown,

    /// <summary>The version the editor read is no longer the latest. Nothing was written.</summary>
    Stale,

    /// <summary>The slug belongs to another recipe, now or in the past. Nothing was written.</summary>
    SlugTaken,
}

internal sealed class RecipeDataLayer(
    IRecipeRepository recipes,
    IRecipeBoxRepository box,
    ITaxonomyProjectionRepository taxonomy,
    IIngredientProjectionRepository ingredients,
    RecipesDbContext context,
    IOutbox outbox,
    IAdminAuditLog audit,
    IClock clock,
    IOptions<RecipeViewRankingOptions> viewRanking,
    ILogger<RecipeDataLayer> logger) : IRecipeDataLayer
{
    /// <summary>
    /// How many times the erasure sweeps before it answers anyway. Three, for Media's reason (PC-95): the first
    /// deletes what was there, the second catches a picture that was in flight, and a third would mean messages are
    /// still arriving long after every path began refusing them, which is a defect to report rather than a loop to
    /// keep running.
    /// </summary>
    private const int ErasurePasses = 3;

    public async Task<IReadOnlyList<DateTimeOffset>> ListSitemapPagesAsync(int pageSize, CancellationToken cancellationToken)
    {
        // One count and one seek per page: a page of 50,000 means a million recipes are twenty small reads, and no
        // recipe's row leaves the database to work out a date.
        var count = await recipes.CountSitemapAsync(cancellationToken).ConfigureAwait(false);
        var pages = new List<DateTimeOffset>((count + pageSize - 1) / pageSize);
        for (var skip = 0; skip < count; skip += pageSize)
        {
            var latest = await recipes.SitemapSliceLastModifiedAsync(skip, pageSize, cancellationToken).ConfigureAwait(false);
            if (latest is null)
            {
                // Recipes left the sitemap between the count and this read: the pages end here.
                break;
            }

            pages.Add(latest.Value);
        }

        return pages;
    }

    public Task<List<RecipeSitemapRow>> ListSitemapPageAsync(int page, int pageSize, CancellationToken cancellationToken) =>
        recipes.ListSitemapSliceAsync(checked((page - 1) * pageSize), pageSize, cancellationToken);

    public Task<SlugOwner?> FindSlugAsync(string slug, CancellationToken cancellationToken) =>
        recipes.FindSlugAsync(slug, cancellationToken);

    public Task<RecipeRecord?> FindPublishedBySlugAsync(string slug, CancellationToken cancellationToken) =>
        recipes.FindPublishedBySlugAsync(slug, cancellationToken);

    public Task<RecipeRecord?> FindPublishedByIdAsync(Guid recipeId, CancellationToken cancellationToken) =>
        recipes.FindPublishedByIdAsync(recipeId, cancellationToken);

    public Task<RecipeRecord?> FindForEditorAsync(Guid recipeId, CancellationToken cancellationToken) =>
        recipes.FindForEditorAsync(recipeId, cancellationToken);

    public Task<List<RecipeSummaryRecord>> ListForEditorAsync(
        string? status, string? query, string? cursor, int take, CancellationToken cancellationToken) =>
        recipes.ListForEditorAsync(status, query, cursor, take, cancellationToken);

    public Task<bool> IsSlugTakenAsync(string slug, Guid? exceptRecipeId, CancellationToken cancellationToken) =>
        recipes.IsSlugTakenAsync(slug, exceptRecipeId, cancellationToken);

    public Task<Dictionary<Guid, Guid>> OwnersOfAsync(
        IReadOnlyList<Guid> assetIds, CancellationToken cancellationToken) =>
        recipes.OwnersOfAsync(assetIds, cancellationToken);

    public Task<Dictionary<Guid, IngredientRef>> DescribeIngredientsAsync(
        IReadOnlyCollection<Guid> ingredientIds, CancellationToken cancellationToken) =>
        recipes.DescribeIngredientsAsync(ingredientIds, cancellationToken);

    public Task<Dictionary<Guid, string>> PurposesOfAsync(
        IReadOnlyList<Guid> assetIds, CancellationToken cancellationToken) =>
        recipes.PurposesOfAsync(assetIds, cancellationToken);

    public Task<IReadOnlyList<ProjectedTermRecord>> FindTermsAsync(
        IReadOnlyCollection<(string Facet, string Key)> keys, CancellationToken cancellationToken) =>
        taxonomy.FindAsync(keys, cancellationToken);

    public Task<Dictionary<string, IReadOnlyList<WordHit>>> FindIngredientWordsAsync(
        IReadOnlyCollection<string> forms, CancellationToken cancellationToken) =>
        ingredients.FindWordsAsync(IngredientLineGrammar.Locale, forms, cancellationToken);

    public Task<(Guid Id, string State)?> FindIngredientByKeyAsync(string key, CancellationToken cancellationToken) =>
        ingredients.FindByKeyAsync(key, cancellationToken);

    public async Task<LineWrite> ConfirmLineAsync(
        Guid recipeId, int version, Guid lineId, LineParse parse, AdminAuditEntryDraft recorded, CancellationToken cancellationToken)
    {
        var outcome = LineWrite.Stale;

        await InTransactionAsync(async ct =>
        {
            Record(recorded);
            outcome = await recipes.ConfirmLineAsync(recipeId, version, lineId, parse, Now(), ct).ConfigureAwait(false);
            if (outcome != LineWrite.Written)
            {
                return false;
            }

            // A confirmed reading can change the ingredient a line names, which a search for it finds by (PC-178).
            await StagePublicationAsync([recipeId], ct).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return outcome;
    }

    public Task<bool> SetTagOverrideAsync(
        Guid recipeId, int version, RecipeTagOverride? wanted, string tag, AdminAuditEntryDraft recorded,
        CancellationToken cancellationToken) =>
        InTransactionAsync(
            // An override changes a diet tag or an allergen flag the public is shown, and a consumer indexes
            // (RP.1.16, PC-196), so the recipe's event goes with it — a clearing included, which puts the computed
            // state back.
            ct => WriteThenStageAsync(recipeId, () =>
            {
                Record(recorded);
                return recipes.SetTagOverrideAsync(recipeId, version, wanted, tag, Now(), ct);
            }, ct),
            cancellationToken);

    public Task<List<RecipeIngredientLineRecord>> ListLinesToParseAsync(Guid? afterLineId, int take, CancellationToken cancellationToken) =>
        recipes.ListLinesToParseAsync(afterLineId, take, cancellationToken);

    public Task<bool> WriteSweptParseAsync(Guid lineId, string text, LineParse parse, CancellationToken cancellationToken) =>
        InTransactionAsync(async ct =>
        {
            if (!await recipes.WriteSweptParseAsync(lineId, text, parse, Now(), ct).ConfigureAwait(false))
            {
                return false;
            }

            // The sweep moves no editor's version, but a line that now names an ingredient is a change the public is
            // shown, so its recipe's event goes with it (PC-178).
            if (await recipes.RecipeOfLineAsync(lineId, ct).ConfigureAwait(false) is { } recipeId)
            {
                await StagePublicationAsync([recipeId], ct).ConfigureAwait(false);
            }

            return true;
        }, cancellationToken);

    public Task<List<LineReviewRecord>> ListForReviewAsync(
        (DateTimeOffset ParsedAt, Guid LineId)? after, int take, CancellationToken cancellationToken) =>
        recipes.ListForReviewAsync(after, take, cancellationToken);

    public async Task<bool> CreateAsync(
        Guid recipeId, RecipeContent content, string slug, RecipeOrigin origin, AdminAuditEntryDraft? recorded,
        CancellationToken cancellationToken)
    {
        var written = await WithoutSlugCollisionAsync(
            slug,
            exceptRecipeId: null,
            () => InTransactionAsync(async ct =>
            {
                // Checked again inside the transaction, so the ordinary case is answered properly rather than by an
                // exception. It is not enough on its own: two editors choosing one slug at the same instant both
                // pass this read under READ COMMITTED, and the unique key is what actually decides between them —
                // which is what WithoutSlugCollisionAsync turns back into an answer.
                if (await recipes.IsSlugTakenAsync(slug, exceptRecipeId: null, ct).ConfigureAwait(false))
                {
                    return false;
                }

                // A session outlives its account by up to the gateway's revalidation interval, so a deleted account
                // can still be the caller for a few minutes. Its erasure has already run and will not run again, so
                // the recipe is written with no author rather than naming someone who asked to be forgotten (PC-137).
                var written = origin;
                if (origin.AuthorAccountId is { } author
                    && await recipes.IsAccountErasedAsync(author, ct).ConfigureAwait(false))
                {
                    written = origin with { AuthorAccountId = null };
                }

                Record(recorded);
                await recipes.AddAsync(recipeId, content, slug, written, Now(), ct).ConfigureAwait(false);
                return true;
            }, cancellationToken),
            cancellationToken).ConfigureAwait(false);

        // A create fails for one reason: the slug belongs to a recipe already. Whether the read or the unique key
        // was what said so does not change the answer.
        return written == SlugWrite.Written;
    }

    public async Task<SaveOutcome> SaveAsync(
        Guid recipeId, RecipeContent content, int version, AdminAuditEntryDraft? recorded,
        CancellationToken cancellationToken, bool keepFormerSlug = true)
    {
        var outcome = SaveOutcome.Saved;

        var written = await WithoutSlugCollisionAsync(
            content.Slug,
            exceptRecipeId: recipeId,
            () => InTransactionAsync(async ct =>
            {
                if (content.Slug is { } slug
                    && await recipes.IsSlugTakenAsync(slug, exceptRecipeId: recipeId, ct).ConfigureAwait(false))
                {
                    outcome = SaveOutcome.SlugTaken;
                    return false;
                }

                Record(recorded);
                if (!await recipes.SaveAsync(recipeId, content, version, Now(), ct, keepFormerSlug).ConfigureAwait(false))
                {
                    // Gone or moved on. Which of the two is Business's to tell, from the read it already made.
                    outcome = SaveOutcome.Stale;
                    return false;
                }

                // A published recipe edited in place shows the public its new face at once (PC-108), so its event is
                // written with the edit. A draft's save stages nothing: it is no one's to index.
                await StagePublicationAsync([recipeId], ct).ConfigureAwait(false);
                return true;
            }, cancellationToken),
            cancellationToken).ConfigureAwait(false);

        return written switch
        {
            SlugWrite.Written => SaveOutcome.Saved,

            // The unique key refused the rename, so the read inside the transaction never got to.
            SlugWrite.Collided => SaveOutcome.SlugTaken,
            _ => outcome,
        };
    }

    public Task<RecipeRecord?> FindForAuthorAsync(Guid recipeId, Guid accountId, CancellationToken cancellationToken) =>
        recipes.FindForAuthorAsync(recipeId, accountId, cancellationToken);

    public Task<List<RecipeSummaryRecord>> ListForAuthorAsync(
        Guid accountId, (DateTimeOffset CreatedAt, Guid Id)? cursor, int take, CancellationToken cancellationToken) =>
        recipes.ListForAuthorAsync(accountId, cursor, take, cancellationToken);

    public async Task<(int OpenDrafts, int SentSince, DateTimeOffset? OldestSend)> CountSubmissionsAsync(
        Guid accountId, DateTimeOffset since, CancellationToken cancellationToken) =>
        (await recipes.CountOpenDraftsAsync(accountId, cancellationToken).ConfigureAwait(false),
            await recipes.CountSubmissionsSinceAsync(accountId, since, cancellationToken).ConfigureAwait(false),
            await recipes.OldestSubmissionSinceAsync(accountId, since, cancellationToken).ConfigureAwait(false));

    public Task<bool> SubmitAsync(
        Guid recipeId, int version, Guid accountId, string title, CancellationToken cancellationToken) =>
        InTransactionAsync(async ct =>
        {
            var submittedAt = Now();

            if (!await recipes.SubmitAsync(recipeId, version, accountId, submittedAt, ct).ConfigureAwait(false))
            {
                return false;
            }

            // In the same transaction as the state change, through the outbox and never from the request after it
            // (`.claude/rules/messaging.md`): the queue learns of a submission only if the submission committed. The
            // version the event names is the one the row now holds, which a decision will be made about.
            outbox.Enqueue(new RecipeSubmittedV1(
                recipeId, version + 1, title, accountId.ToString(), submittedAt));

            // One save for all three: the recipe's new state, the account's record of having sent it, and the
            // message to the queue. The queue learns of a submission only if the submission committed.
            await context.SaveChangesAsync(ct).ConfigureAwait(false);

            // Nothing is staged for Search or Household: a submitted recipe is not public, and nothing about it is
            // anyone's to index until a moderator says so (RP.3.2).
            return true;
        }, cancellationToken);

    public Task<bool> MarkPublishedAsync(
        Guid recipeId, int version, DateTimeOffset publishedAt, AdminAuditEntryDraft recorded,
        CancellationToken cancellationToken) =>
        InTransactionAsync(
            ct => WriteThenStageAsync(recipeId, () =>
            {
                Record(recorded);
                return recipes.MarkPublishedAsync(recipeId, version, publishedAt, Now(), ct);
            }, ct),
            cancellationToken);

    public async Task<TestKitchenWrite> ApplyTestKitchenAsync(
        Guid recipeId, long revision, DateTimeOffset? testedAt, string? notes,
        Func<TestKitchenWrite, AdminAuditEntryDraft> recorded, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(recorded);
        var written = TestKitchenWrite.Ignored;

        await InTransactionAsync(async ct =>
        {
            written = await recipes
                .ApplyTestKitchenAsync(recipeId, revision, testedAt, notes, Now(), ct)
                .ConfigureAwait(false);

            if (written is TestKitchenWrite.Ignored)
            {
                return false;
            }

            if (written is not TestKitchenWrite.Unchanged)
            {
                // Recorded and published in the write's own transaction, once the row has said what it was: the audit
                // row commits with the change it describes, as the staged publication does, and a write that changed
                // nothing a reader sees records nothing and tells nobody.
                Record(recorded(written));
                await StagePublicationAsync([recipeId], ct).ConfigureAwait(false);
            }

            return true;
        }, cancellationToken).ConfigureAwait(false);

        return written;
    }

    public Task<bool> ApplyModerationAsync(
        Guid recipeId, int version, string status, DateTimeOffset? publishedAt, bool leavingThePublic,
        AdminAuditEntryDraft recorded, CancellationToken cancellationToken) =>
        InTransactionAsync(async ct =>
        {
            Record(recorded);

            if (!await recipes.MarkModeratedAsync(recipeId, version, status, publishedAt, Now(), ct).ConfigureAwait(false))
            {
                return false;
            }

            if (leavingThePublic)
            {
                // The recipe is no longer published, so StagePublicationAsync would write nothing: a consumer is
                // told it has gone instead, on a revision from the same sequence as its publications.
                await StageHidingAsync(recipeId, status, ct).ConfigureAwait(false);
                return true;
            }

            await StagePublicationAsync([recipeId], ct).ConfigureAwait(false);
            return true;
        }, cancellationToken);

    public async Task<(List<(RecipeRecord Recipe, long Revision)> Recipes, int IdsRead, Guid? LastIdRead)> ListPublishedAsync(
        Guid? after, int take, CancellationToken cancellationToken)
    {
        var page = await recipes.ListPublishedRevisionsAsync(after, take, cancellationToken).ConfigureAwait(false);
        var found = new List<(RecipeRecord, long)>(page.Count);

        foreach (var (id, revision) in page)
        {
            // A recipe that left the public between the two reads is left off: the next event about it says so.
            if (await recipes.FindPublishedByIdAsync(id, cancellationToken).ConfigureAwait(false) is { } recipe)
            {
                found.Add((recipe, revision));
            }
        }

        // Paged on the ids read, not on the recipes kept, so one that left the public meanwhile never ends the sweep.
        return (found, page.Count, page.Count == 0 ? null : page[^1].Id);
    }

    public async Task<bool> ProjectPictureAsync(PictureUpdate update, CancellationToken cancellationToken)
    {
        // Checked here, as late as possible before the write: Identity's deletion reaches Recipes and Media
        // independently, and Media publishes a picture from its worker, so one can be delivered after this
        // projection has already been swept (PC-101).
        if (await recipes.IsAccountErasedAsync(update.OwnerAccountId, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        return await InTransactionAsync(async ct =>
        {
            await recipes.ProjectPictureAsync(update, ct).ConfigureAwait(false);

            // A picture already on a published recipe can arrive again with new words beside it; a card draws them.
            var showing = await recipes.ListPublishedShowingAsync([update.Picture.AssetId], ct).ConfigureAwait(false);
            await StagePublicationAsync(showing, ct).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Tombstone, then sweep until nothing is left, then answer.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The tombstone is written and committed first, so every projection path refuses from that moment
    /// (<see cref="ProjectPictureAsync"/>). Only then are the rows deleted.
    /// </para>
    /// <para>
    /// Then it sweeps again, and keeps sweeping while it finds anything: a <c>MediaReady</c> that had already
    /// passed its own tombstone check can still commit during the first pass, and Recipes must not tell Identity it
    /// is finished while one of those is in the projection. The loop is bounded — every pass refuses more and
    /// creates nothing — and a pass that still finds rows after the last is logged rather than hidden.
    /// </para>
    /// </remarks>
    public async Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken)
    {
        await recipes.TombstoneAccountAsync(accountId, Now(), cancellationToken).ConfigureAwait(false);

        var erased = 0;

        for (var pass = 0; pass < ErasurePasses; pass++)
        {
            var assetIds = await recipes.ListPictureIdsOfAsync(accountId, cancellationToken).ConfigureAwait(false);
            if (assetIds.Count == 0)
            {
                break;
            }

            // The published recipes that showed one at the top lose it, and their card with it (PC-178).
            var showing = await recipes.ListPublishedShowingAsync(assetIds, cancellationToken).ConfigureAwait(false);

            erased += await recipes.ErasePicturesAsync(assetIds, Now(), cancellationToken).ConfigureAwait(false);

            await StagePublicationAsync(showing, cancellationToken).ConfigureAwait(false);

            if (pass == ErasurePasses - 1)
            {
                logger.LogError(
                    "An account's pictures were still arriving after {Passes} erasure passes; {Count} were erased in the last.",
                    ErasurePasses,
                    assetIds.Count);
            }
        }

        // Its recipes stay and lose their byline (PC-137). Staged here and saved below with the answer, so Identity is
        // told Recipes has finished only once the account is no longer named as anyone's author. A recipe created
        // after the tombstone cannot name the account: an author comes from a live session, and a deleted account
        // has none for long, and a create checks the tombstone before it writes one (CreateAsync).
        await recipes.StageAuthorErasureAsync(accountId, Now(), cancellationToken).ConfigureAwait(false);

        // And whom the tag overrides name (RP.1.9): the rows are the recipes', the name is the person's.
        await recipes.StageModeratorErasureAsync(accountId, cancellationToken).ConfigureAwait(false);

        // Every admin action this account took stays and loses its actor (RP.3.1): an audit outlives the person, and
        // clearing the actor is the one change the log's append-only trigger allows.
        await AdminAuditDataErasure.EraseAccountAsync(context, accountId, cancellationToken).ConfigureAwait(false);

        // And every record of this account having sent a recipe (RP.3.5): its own, and the queue in Community keeps
        // what was decided about each (PC-308).
        await recipes.StageSubmissionErasureAsync(accountId, cancellationToken).ConfigureAwait(false);

        // And every record of its having asked for a draft to be read over (RP.3.6, PC-317). The proposals those
        // asks produced are the recipe's and name nobody, so they go only where the recipe does.
        await recipes.StageAssistErasureAsync(accountId, cancellationToken).ConfigureAwait(false);

        // The recipe box goes outright (RP.1.19): the saves, the shelves and the private notes are the account's
        // own, so there is nothing of them worth keeping without the person whose box it was.
        await box.StageAccountErasureAsync(accountId, cancellationToken).ConfigureAwait(false);

        await TransportDataErasure.EraseAccountAsync(context, accountId.ToString(), cancellationToken).ConfigureAwait(false);
        await AnalyticsDataErasure.EraseAccountAsync(context, accountId, cancellationToken).ConfigureAwait(false);

        // Recipes' answer, in the same save as the last of the erasure, so Identity is told only if the erasure
        // committed (PC-53).
        outbox.Enqueue(new AccountDataErasedV1(accountId.ToString(), Now()));
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return erased;
    }

    /// <summary>A write that answers whether it happened, followed by the recipe's event when it did.</summary>
    private async Task<bool> WriteThenStageAsync(Guid recipeId, Func<Task<bool>> write, CancellationToken cancellationToken)
    {
        if (!await write().ConfigureAwait(false))
        {
            return false;
        }

        await StagePublicationAsync([recipeId], cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// Writes <c>Recipes.RecipeVersionPublished.v1</c> for each of <paramref name="recipeIds"/> that is published,
    /// into the outbox, in the caller's transaction (RP.1.13, PC-178): its revision advanced, and the recipe read back
    /// as the public read now answers it. A recipe that is not published, or not from a public source, gets nothing.
    /// </summary>
    /// <remarks>
    /// Read after the write, inside the same transaction, so the message is what was committed and never what was
    /// about to be. Every path that changes what a published recipe shows calls this; a path that forgets is caught by
    /// <c>RecipePublicationTests</c>, which drive each one.
    /// </remarks>
    private async Task StagePublicationAsync(IEnumerable<Guid> recipeIds, CancellationToken cancellationToken)
    {
        var staged = false;

        foreach (var recipeId in recipeIds.Distinct())
        {
            if (await recipes.AdvancePublicRevisionAsync(recipeId, cancellationToken).ConfigureAwait(false) is not { } revision)
            {
                continue;
            }

            var recipe = await recipes.FindPublishedByIdAsync(recipeId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("A published recipe could not be read back in its own transaction.");

            outbox.Enqueue(RecipePublication.ToEvent(recipe, revision));
            staged = true;
        }

        if (staged)
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Writes <c>Recipes.RecipeHidden.v1</c> into the outbox, in the caller's transaction (RP.3.2): the one message
    /// that says a recipe a consumer holds must stop being shown.
    /// </summary>
    /// <remarks>
    /// Its revision comes from the recipe's own sequence, advanced whatever state it is now in, so a publication
    /// still in flight when the recipe was hidden is older than this and a consumer leaves it out.
    /// </remarks>
    private async Task StageHidingAsync(Guid recipeId, string status, CancellationToken cancellationToken)
    {
        // Only a publishable source has a revision to advance, and only a recipe that was public is staged here, so
        // there is no honest way to answer nothing: a message that said the recipe had gone would never be sent, and
        // every consumer would go on showing it. Thrown rather than returned, so the delivery is retried and then
        // dead-lettered where it can be seen (PC-268).
        if (await recipes.AdvanceRevisionAsync(recipeId, cancellationToken).ConfigureAwait(false) is not { } revision)
        {
            throw new InvalidOperationException(
                "A recipe leaving the public has no revision to say so on; its consumers would keep showing it.");
        }

        var recipe = await recipes.FindForEditorAsync(recipeId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("A recipe could not be read back in its own transaction.");

        outbox.Enqueue(new RecipeHiddenV1(recipeId, revision, recipe.Slug, status, Now()));
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<int> RewriteMergedTermsPageAsync(int take, CancellationToken cancellationToken)
    {
        var rewritten = 0;

        await InTransactionAsync(async ct =>
        {
            var page = await recipes.ListNamingMergedTermsAsync(take, ct).ConfigureAwait(false);
            rewritten = page.Count;
            if (page.Count == 0)
            {
                return false;
            }

            await recipes.StageSurvivingTermsAsync(page, ct).ConfigureAwait(false);
            await context.SaveChangesAsync(ct).ConfigureAwait(false);

            // The published ones say what they are now, so Search — which copies a recipe's terms and never works
            // out a merge for itself — follows. A draft has nobody to tell.
            await StagePublicationAsync(page, ct).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return rewritten;
    }

    public async Task<(int Published, bool More)> RefreshTagsPageAsync(int take, CancellationToken cancellationToken)
    {
        var published = 0;
        var more = false;

        await InTransactionAsync(async ct =>
        {
            // Read inside the transaction, and tracked: an execution-strategy retry clears what the failed attempt
            // tracked, and the place this pass reaches is written back onto this very row.
            var queued = await recipes.ListTagRefreshesAsync(1, ct).ConfigureAwait(false);
            if (queued.Count == 0)
            {
                return false;
            }

            var refresh = queued[0];
            more = true;

            // The ingredient and every duplicate merged into it: a line naming a duplicate is judged by the
            // survivor's answers, so a change to those moves that line's recipe too (PC-155).
            var ingredientIds = await recipes.ListIngredientAndMergedAsync(refresh.IngredientId, ct).ConfigureAwait(false);
            if (ingredientIds.Count == 0)
            {
                ingredientIds = [refresh.IngredientId];
            }

            var page = await recipes.ListPublishedUsingIngredientsAsync(
                ingredientIds, refresh.ResumeAfterRecipeId, take, ct).ConfigureAwait(false);

            await StagePublicationAsync(page, ct).ConfigureAwait(false);
            published = page.Count;

            // A short page is the last one: the row goes, and the ingredient is not read again until its answers
            // change once more. The place reached is written with the events, so a pass that stops resumes here.
            var finished = page.Count < take;
            more = !finished;
            recipes.StageTagRefreshProgress(refresh, page.Count == 0 ? refresh.ResumeAfterRecipeId : page[^1], finished);
            await context.SaveChangesAsync(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return (published, more);
    }

    public async Task<int> PublishViewRankingAsync(CancellationToken cancellationToken)
    {
        var named = 0;

        await InTransactionAsync(async ct =>
        {
            var ranking = viewRanking.Value;
            var to = Now();
            var from = to - ranking.Window;
            var counted = await recipes
                .TopViewedAsync(from, to, ranking.TopRecipes, ranking.MaxRowsRead, ct).ConfigureAwait(false);
            if (counted.Top.Count == 0)
            {
                return false;
            }

            // A recipe viewed inside the window and hidden since is dropped here rather than left for the consumer:
            // a snapshot never names a recipe this service would not answer for publicly now.
            var published = (await recipes
                    .ListPublishedAmongAsync([.. counted.Top.Select(entry => entry.Id)], ct).ConfigureAwait(false))
                .ToHashSet();

            var ranked = counted.Top
                .Where(entry => published.Contains(entry.Id))
                .Select(entry => new RecipeViewCountV1(entry.Id, entry.Count))
                .ToList();

            if (ranked.Count == 0)
            {
                return false;
            }

            outbox.Enqueue(new RecipeViewsRankedV1(from, to, to, counted.Capped, ranked));
            await context.SaveChangesAsync(ct).ConfigureAwait(false);
            named = ranked.Count;
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return named;
    }

    /// <summary>The instant a write records, so a test's clock is the one the rows carry.</summary>
    private DateTimeOffset Now() => clock.UtcNow;

    /// <summary>
    /// Runs a write that may insert a slug, and reports the unique key's refusal as an answer rather than a fault.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every slug is checked before it is written, and the check is not enough on its own: two editors choosing one
    /// slug at the same instant both read it as free under READ COMMITTED, and <c>UX_RecipeSlugs</c> is what decides
    /// between them. Without this the loser's request became a 500 — a correct refusal reported as a fault. Now it
    /// is the same <c>recipes.recipe.slug_taken.conflict</c> the sequential case gets, which is what it is.
    /// </para>
    /// <para>
    /// The slug is read again before the exception is swallowed, so only a real collision is turned into an answer.
    /// Any other constraint this write could break is still a fault, and still reaches the exception handler.
    /// </para>
    /// </remarks>
    /// <param name="slug">The slug the write inserts, or null when it inserts none.</param>
    /// <param name="exceptRecipeId">The recipe allowed to hold the slug already: its own former slug comes back.</param>
    /// <param name="write">The write.</param>
    /// <param name="cancellationToken">The request's token.</param>
    private async Task<SlugWrite> WithoutSlugCollisionAsync(
        string? slug, Guid? exceptRecipeId, Func<Task<bool>> write, CancellationToken cancellationToken)
    {
        try
        {
            return await write().ConfigureAwait(false) ? SlugWrite.Written : SlugWrite.Refused;
        }
        catch (DbUpdateException exception) when (exception is not DbUpdateConcurrencyException && slug is not null)
        {
            // The transaction rolled back with it, so nothing of the losing write was kept.
            context.ChangeTracker.Clear();

            if (!await recipes.IsSlugTakenAsync(slug, exceptRecipeId, cancellationToken).ConfigureAwait(false))
            {
                throw;
            }

            logger.LogInformation("Two writes chose one slug at once; the later one is refused as taken.");
            return SlugWrite.Collided;
        }
    }

    /// <summary>
    /// One transaction around several repository calls, committed only when <paramref name="work"/> answers true.
    /// Run under the context's execution strategy, so a transient SQL Server failure retries the whole unit rather
    /// than half of it; begun only when there is none already, because a message handler brings its own
    /// (<c>BuildingBlocks.Messaging</c>).
    /// </summary>
    /// <summary>
    /// Records the admin action Business decided, inside the transaction that is about to write it (RP.3.1, AD-09).
    /// Here rather than in Business because <see cref="InTransactionAsync"/> clears the change tracker when it opens
    /// the transaction, and because a write that refuses rolls the row back with itself.
    /// </summary>
    /// <summary>
    /// Records an admin or moderator action in the transaction that writes the change (RP.3.1, AD-09). Null records
    /// nothing, which is what an author's own write of their own recipe is (RP.3.5): the admin audit log is for
    /// what staff did, and every action it declares names the platform role it was taken in — a cook writing their
    /// recipe holds none of them (PC-309).
    /// </summary>
    private void Record(AdminAuditEntryDraft? recorded)
    {
        if (recorded is not null)
        {
            audit.Record(recorded);
        }
    }

    private Task<bool> InTransactionAsync(Func<CancellationToken, Task<bool>> work, CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is not null)
        {
            // Already inside one — a consumer host's, which also writes the inbox row in it. The tracker cannot be
            // cleared and the transaction cannot be rolled back here, both of which belong to whoever opened it, so a
            // refused write takes back only what this call added: the audit row it recorded before trying
            // (RP.3.2, PC-266). Without this, a transition the repository refuses would still be recorded by the
            // handler's own SaveChanges.
            return WithoutRecordingARefusalAsync(work, cancellationToken);
        }

        var strategy = context.Database.CreateExecutionStrategy();
        return strategy.ExecuteAsync(async ct =>
        {
            // A retried attempt starts from what the database holds, not from what the failed one left tracked.
            context.ChangeTracker.Clear();
            await using var transaction = await context.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

            if (!await work(ct).ConfigureAwait(false))
            {
                await transaction.RollbackAsync(ct).ConfigureAwait(false);
                context.ChangeTracker.Clear();
                return false;
            }

            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken);
    }
    /// <summary>
    /// Runs <paramref name="work"/> in the transaction already open and, when it refuses, detaches every admin audit
    /// row it added, so a change that did not happen is not recorded (RP.3.2, PC-266).
    /// </summary>
    private async Task<bool> WithoutRecordingARefusalAsync(
        Func<CancellationToken, Task<bool>> work, CancellationToken cancellationToken)
    {
        if (await work(cancellationToken).ConfigureAwait(false))
        {
            return true;
        }

        audit.Forget();
        return false;
    }

}

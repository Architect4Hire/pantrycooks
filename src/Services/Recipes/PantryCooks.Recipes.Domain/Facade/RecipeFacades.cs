using PantryCooks.BuildingBlocks.Analytics;
using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Community.Contracts;
using PantryCooks.Editorial.Contracts;
using PantryCooks.Media.Contracts;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain.Business;
using PantryCooks.Recipes.Domain.Data;
using PantryCooks.Recipes.Domain.Managers.Ingredients;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Domain.Managers.Scaling;
using PantryCooks.Recipes.Domain.Managers.Tags;
using PantryCooks.Recipes.Domain.Managers.Taxonomy;
using PantryCooks.Recipes.Domain.Managers.Views;

namespace PantryCooks.Recipes.Domain.Facade;

/// <summary>
/// Reading a recipe (<c>/api/v1/recipes</c>). Public: a published recipe is what an anonymous visitor's page is
/// served, and nothing else is ever answered.
/// </summary>
public interface IRecipeFacade
{
    /// <summary>
    /// The published recipe a slug names. A retired slug answers the recipe it was renamed from, naming the slug
    /// that was asked for, so the page can redirect to the canonical one (RC-01).
    /// </summary>
    Task<OperationResult<RecipeServiceModel>> GetBySlugAsync(string? slug, CancellationToken cancellationToken);

    /// <summary>
    /// The same recipe with its ingredient lines scaled to <paramref name="servings"/> (RP.2.1, CK-01), from
    /// <see cref="ScalingLimits.MinServings"/> to <see cref="ScalingLimits.MaxServings"/>; null reads it as written. A
    /// recipe that does not say how many it serves is answered as written, with no <c>scaling</c>.
    /// </summary>
    Task<OperationResult<RecipeServiceModel>> GetBySlugAsync(string? slug, int? servings, CancellationToken cancellationToken);

    /// <summary>
    /// The same recipe scaled to <paramref name="servings"/> and shown in <paramref name="units"/> — <c>us</c> or
    /// <c>metric</c> — when either is given (RP.2.2, CK-02); null reads that part as written.
    /// </summary>
    Task<OperationResult<RecipeServiceModel>> GetBySlugAsync(
        string? slug, int? servings, string? units, CancellationToken cancellationToken);
}

/// <summary>
/// A published recipe's lines as a shopping list takes them (SL-01, RP.5.2): Household's one read, when a cook adds the
/// recipe to a list. Service tokens only, on the internal route.
/// </summary>
public interface IRecipeShoppingFacade
{
    /// <summary>
    /// At <paramref name="servings"/> and in <paramref name="units"/>, checked as the public read checks them; a refusal
    /// is <c>recipes.recipe.invalid</c>, and a recipe that is not published <c>recipes.recipe.not_found</c>.
    /// </summary>
    Task<OperationResult<RecipeShoppingV1>> ForShoppingAsync(
        Guid recipeId, int? servings, string? units, CancellationToken cancellationToken);
}

/// <summary>
/// Publishing how often each of the most-viewed published recipes was looked at over the last week (RP.1.17,
/// PC-202). Called by Recipes' own scheduled pass and by nothing else: there is no route, because it is not a
/// question anyone may ask — a view count is a signal for Search's trending row, never a figure shown to a visitor.
/// </summary>
public interface IRecipeViewRankingFacade
{
    /// <summary>One pass. How many recipes the snapshot named, or 0 when none was published.</summary>
    Task<int> PublishRankingAsync(CancellationToken cancellationToken);
}

/// <summary>
/// The recipes' sitemap (RP.1.12, NF-06): published recipes whose canonical page is PantryCooks', a page at a time,
/// for the SSR host to write as sitemap files. Anonymous, like the recipe read.
/// </summary>
public interface IRecipeSitemapFacade
{
    /// <summary>How the sitemap is paged, and each page's latest change.</summary>
    Task<OperationResult<RecipeSitemapIndexServiceModel>> GetIndexAsync(CancellationToken cancellationToken);

    /// <summary>One page of it, from 1; a page past the last is not found.</summary>
    Task<OperationResult<RecipeSitemapPageServiceModel>> GetPageAsync(int page, CancellationToken cancellationToken);
}

/// <summary>
/// The published recipes as another service's copy of them is filled from (RP.1.13, PC-179): Recipes' internal read,
/// service tokens only. Everything in it is already public.
/// </summary>
public interface IRecipePublicationFacade
{
    /// <summary>The page of published recipes after <paramref name="after"/>, or the first page.</summary>
    Task<PublishedRecipesPageV1> PublishedForServicesAsync(Guid? after, CancellationToken cancellationToken);
}

/// <summary>
/// The editors' recipe routes (<c>/api/v1/admin/recipes</c>), behind the <c>Editor</c> platform role. There is no
/// public way to write a recipe until the community submission prompt (CM-01).
/// </summary>
public interface IRecipeAdminFacade
{
    Task<OperationResult<AdminRecipePageServiceModel>> ListAsync(
        string? query, string? status, string? cursor, int? limit, CancellationToken cancellationToken);

    Task<OperationResult<AdminRecipeServiceModel>> GetAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>
    /// A new draft. Its author is the signed-in account that asked, and its source is <c>editorial</c>: neither is
    /// ever taken from the request (PC-134, PC-135).
    /// </summary>
    Task<OperationResult<AdminRecipeServiceModel>> CreateAsync(
        CreateRecipeViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<AdminRecipeServiceModel>> SaveAsync(
        Guid recipeId, SaveRecipeViewModel input, CancellationToken cancellationToken);

    /// <summary>Makes the recipe public from the version the editor read.</summary>
    Task<OperationResult<AdminRecipeServiceModel>> PublishAsync(
        Guid recipeId, int version, CancellationToken cancellationToken);

    /// <summary>
    /// A person's reading of one ingredient line (RP.1.8, PC-145): kept in place of the parser's until the line's text
    /// changes. The <c>Editor</c> role's, as every content write is.
    /// </summary>
    Task<OperationResult<AdminRecipeServiceModel>> ConfirmLineAsync(
        Guid recipeId, Guid lineId, ConfirmIngredientLineViewModel input, CancellationToken cancellationToken);

    /// <summary>The ingredient lines waiting for a person, oldest first (PC-145).</summary>
    Task<OperationResult<AdminLineReviewPageServiceModel>> ReviewQueueAsync(
        string? cursor, int? limit, CancellationToken cancellationToken);
}

/// <summary>
/// A moderator's overrides of a recipe's diet tags and allergen flags (RP.1.9, RC-07). The <c>Moderator</c> role's;
/// the moderator is whoever the session says, never a request field.
/// </summary>
public interface IRecipeTagFacade
{
    Task<OperationResult<AdminRecipeServiceModel>> SetAsync(
        Guid recipeId, string tag, SetRecipeTagViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<IReadOnlyList<RecipeTagAuditServiceModel>>> AuditAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>
    /// Publishes again every published recipe whose diet tags or allergen flags a changed Catalog answer may have
    /// moved (RP.1.16, PC-197). Called by <c>TagRefreshSweep</c> and by nothing else; no caller's account is involved.
    /// </summary>
    /// <returns>How many recipes were published again.</returns>
    Task<int> SweepTagRefreshesAsync(CancellationToken cancellationToken);
}

/// <summary>
/// The projection of Media's ready pictures, called by the consumer of <c>Media.MediaReady.v1</c> and by nothing
/// else (<c>.claude/rules/backend.md</c>: an event consumer calls a facade, like any other caller).
/// </summary>
public interface IRecipePictureFacade
{
    Task<bool> ApplyReadyPictureAsync(
        MediaReadyV1 picture, DateTimeOffset occurredAt, CancellationToken cancellationToken);
}

/// <summary>
/// The projection of Catalog's managed taxonomy (RP.1.6), called by the consumer of
/// <c>Catalog.TaxonomyTermChanged.v1</c> and by the Api's startup backfill, and by nothing else.
/// </summary>
public interface IRecipeTaxonomyFacade
{
    /// <summary>
    /// Applies one term as Catalog published it: what it did, and why when the term cannot be kept, which the consumer
    /// turns into a dead-lettered message.
    /// </summary>
    Task<(TermApplication Outcome, string? Problem)> ApplyTermAsync(TaxonomyTermChangedV1 term, CancellationToken cancellationToken);

    /// <summary>
    /// Reads every term from Catalog's internal API and applies each that is newer than the projection's (PC-130).
    /// Throws when Catalog cannot be reached, for the caller to try again.
    /// </summary>
    /// <returns>How many terms changed.</returns>
    Task<int> BackfillAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Rewrites every recipe that names a merged term to name its survivor, publishing again the ones a visitor can
    /// read (AD-04, RP.4.5). Called by <c>TaxonomyMergeSweep</c> and by nothing else; no caller's account is involved.
    /// </summary>
    /// <returns>How many recipes were rewritten.</returns>
    Task<int> SweepMergesAsync(CancellationToken cancellationToken);
}

/// <summary>
/// The projection of Catalog's canonical ingredients (RP.1.8), called by the consumer of
/// <c>Catalog.IngredientChanged.v1</c> and by the Api's startup backfill, and by nothing else.
/// </summary>
public interface IRecipeIngredientFacade
{
    /// <summary>Applies one ingredient as Catalog published it: what it did, and why when it cannot be kept.</summary>
    Task<(IngredientApplication Outcome, string? Problem)> ApplyIngredientAsync(IngredientChangedV1 ingredient, CancellationToken cancellationToken);

    /// <summary>
    /// Reads every ingredient from Catalog's internal API, page by page, and applies each that is newer than the
    /// projection's (PC-141). Throws when Catalog cannot be reached, for the caller to try again.
    /// </summary>
    /// <returns>How many ingredients changed.</returns>
    Task<int> BackfillAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Parses again every line that is not settled — unparsed, waiting for a person, or parsed by an older grammar —
    /// so the projection's new words reach them without an editor's save (PC-145). Never a confirmed line.
    /// </summary>
    /// <returns>How many lines' parses changed.</returns>
    Task<int> SweepLinesAsync(CancellationToken cancellationToken);
}

/// <summary>
/// What a moderator's decision does to a recipe (RP.3.2, AD-02), called by its handler for
/// <c>Community.ModerationDecided.v1</c>. There is no route: a submitted recipe reaches <c>published</c> or
/// <c>hidden</c> on that message and nowhere else (<c>.claude/rules/recipes.md</c>, "Sources and states").
/// </summary>
public interface IRecipeModerationFacade
{
    /// <summary>
    /// Applies one decision and answers what it did. Idempotent: a recipe already in the state the decision asks for
    /// is left alone, and a decision about a version the recipe has moved on from writes nothing.
    /// </summary>
    Task<ModerationApplication> ApplyAsync(ModerationDecidedV1 decision, CancellationToken cancellationToken);
}

/// <summary>
/// The test kitchen's verdict on a recipe (ED-01, RP.4.2): what Editorial's <c>RecipeTested</c> does to the recipe's
/// own mark, and which recipe the desk is looking at.
/// </summary>
/// <remarks>
/// No route of Recipes' own records a verdict any more: RP.1.7's interim <c>PUT …/test-kitchen</c> was retired with
/// RP.4.2, which gave the <c>TestKitchen</c> role its own desk in Editorial (PC-138). What is left here is applying
/// what that desk decided, and answering the one read it makes.
/// </remarks>
public interface IRecipeTestKitchenFacade
{
    /// <summary>
    /// Applies one verdict and answers what it did. Idempotent: a verdict no newer than the one in effect, and one
    /// about a recipe the kitchen does not test, both write nothing.
    /// </summary>
    Task<TestKitchenApplication> ApplyAsync(RecipeTestedV1 verdict, CancellationToken cancellationToken);

    /// <summary>
    /// Which recipe an id names, for the desk recording a verdict about it. Null for a recipe nobody has and for an
    /// account's own private copy alike (PC-136).
    /// </summary>
    Task<RecipeTestSubjectV1?> DescribeAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>The same, by a slug the recipe holds now or used to hold.</summary>
    Task<RecipeTestSubjectV1?> DescribeBySlugAsync(string slug, CancellationToken cancellationToken);

    /// <summary>
    /// Marks a recipe tested with <b>no verdict behind it</b>: the development sample library's own mark (RP.1.17),
    /// there being no route that sets one. Written at revision 0, which every verdict Editorial publishes then
    /// supersedes — its own numbering starts at 1 — so a seeded badge never silently swallows the kitchen's first
    /// real verdict about that recipe.
    /// </summary>
    Task<TestKitchenApplication> SeedTestedAsync(
        Guid recipeId, string? notes, CancellationToken cancellationToken);
}

/// <summary>
/// Recipes' part of an account's deletion (PC-53, PC-101), called by its handler for
/// <c>Identity.AccountDeletionRequested.v1</c>.
/// </summary>
public interface IRecipeErasureFacade
{
    /// <summary>
    /// Erases every picture of the account from the projection, takes those pictures off the recipes that showed
    /// them, and publishes Recipes' answer. Idempotent: an account with nothing left still answers, because the
    /// inbox is what makes a delivery happen once and Identity is still owed the reply.
    /// </summary>
    /// <returns>How many pictures were erased.</returns>
    Task<int> EraseAccountAsync(string accountId, CancellationToken cancellationToken);
}

internal sealed class RecipeSitemapFacade(IRecipeSitemapBusiness sitemap) : IRecipeSitemapFacade
{
    public Task<OperationResult<RecipeSitemapIndexServiceModel>> GetIndexAsync(CancellationToken cancellationToken) =>
        sitemap.GetIndexAsync(cancellationToken);

    public Task<OperationResult<RecipeSitemapPageServiceModel>> GetPageAsync(int page, CancellationToken cancellationToken) =>
        sitemap.GetPageAsync(page, cancellationToken);
}

internal sealed class RecipePublicationFacade(IRecipePublicationBusiness publications) : IRecipePublicationFacade
{
    public Task<PublishedRecipesPageV1> PublishedForServicesAsync(Guid? after, CancellationToken cancellationToken) =>
        publications.ListAsync(after, cancellationToken);
}

internal sealed class RecipeShoppingFacade(IRecipeReadBusiness recipes) : IRecipeShoppingFacade
{
    public async Task<OperationResult<RecipeShoppingV1>> ForShoppingAsync(
        Guid recipeId, int? servings, string? units, CancellationToken cancellationToken)
    {
        if (RecipeFacade.ReadProblem(servings, units) is { } problem)
        {
            return problem;
        }

        // Not a view: nobody looked at a page (PC-232's rule), so nothing is recorded in the funnel.
        return await recipes.ForShoppingAsync(recipeId, servings, units, cancellationToken).ConfigureAwait(false) is { } lines
            ? lines
            : OperationError.Of(RecipeErrorCodes.RecipeNotFound, "There is no such recipe.");
    }
}

internal sealed class RecipeFacade(IRecipeReadBusiness recipes, IAnalyticsLog analytics) : IRecipeFacade
{
    public Task<OperationResult<RecipeServiceModel>> GetBySlugAsync(string? slug, CancellationToken cancellationToken) =>
        GetBySlugAsync(slug, servings: null, cancellationToken);

    public Task<OperationResult<RecipeServiceModel>> GetBySlugAsync(
        string? slug, int? servings, CancellationToken cancellationToken) =>
        GetBySlugAsync(slug, servings, units: null, cancellationToken);

    /// <summary>Why a serving count or a measuring system cannot be read at, or null when both can.</summary>
    internal static OperationError? ReadProblem(int? servings, string? units) =>
        units is not null && !MeasuringSystems.All.Contains(units, StringComparer.Ordinal)
            ? OperationError.ForField(
                RecipeErrorCodes.RecipeInvalid,
                "The measuring system can't be used.",
                "units",
                $"Choose one of: {string.Join(", ", MeasuringSystems.All)}.")
            : servings is < ScalingLimits.MinServings or > ScalingLimits.MaxServings
                ? OperationError.ForField(
                    RecipeErrorCodes.RecipeInvalid,
                    "The serving count can't be used.",
                    "servings",
                    $"Choose a whole number of servings from {ScalingLimits.MinServings} to {ScalingLimits.MaxServings}.")
                : null;

    public async Task<OperationResult<RecipeServiceModel>> GetBySlugAsync(
        string? slug, int? servings, string? units, CancellationToken cancellationToken)
    {
        if (ReadProblem(servings, units) is { } problem)
        {
            return problem;
        }

        var result = await recipes.GetBySlugAsync(slug, servings, units, cancellationToken).ConfigureAwait(false);

        // One answered public read is one recipe page served, and so one view in the funnel (RP.0.11): which recipe
        // and where, never who, and never where the visitor came from — a referrer is a string no field may hold.
        // A refused read records nothing. This is the signal Search's trending row is ranked on (RP.1.17, PC-202).
        // A scaled read is not another view (PC-232): each press of the servings stepper reads the recipe again, and
        // counting those would rank a recipe by how often one cook changed their mind. A read in another measuring system
        // is the same page again too (RP.2.2): the toggle, and a signed-in cook's preference applied after load.
        if (result.Succeeded && servings is null && units is null)
        {
            analytics.Record(AnalyticsEventNames.RecipeViewed, fields => fields
                .Id(RecipeViews.RecipeIdField, result.Value.Id)
                .Choice("surface", RecipeViews.Surface));
        }

        return result;
    }
}

internal sealed class RecipeViewRankingFacade(IRecipeViewRankingBusiness ranking) : IRecipeViewRankingFacade
{
    public Task<int> PublishRankingAsync(CancellationToken cancellationToken) => ranking.PublishAsync(cancellationToken);
}

internal sealed class RecipeAdminFacade(IRecipeAdminBusiness recipes, ICurrentCaller caller) : IRecipeAdminFacade
{
    public Task<OperationResult<AdminRecipePageServiceModel>> ListAsync(
        string? query, string? status, string? cursor, int? limit, CancellationToken cancellationToken) =>
        recipes.ListAsync(query, status, cursor, limit, cancellationToken);

    public Task<OperationResult<AdminRecipeServiceModel>> GetAsync(Guid recipeId, CancellationToken cancellationToken) =>
        recipes.GetAsync(recipeId, cancellationToken);

    public Task<OperationResult<AdminRecipeServiceModel>> CreateAsync(
        CreateRecipeViewModel input, CancellationToken cancellationToken) =>
        recipes.CreateAsync(
            input,

            // The author is whoever the gateway's token says is asking, and nothing in the request can say otherwise
            // (.claude/rules/tenancy.md, "Resolution"). The editors' route is the editorial desk's.
            new RecipeOrigin(Guid.TryParse(caller.AccountId, out var author) ? author : null, RecipeSources.Editorial),
            cancellationToken);

    public Task<OperationResult<AdminRecipeServiceModel>> SaveAsync(
        Guid recipeId, SaveRecipeViewModel input, CancellationToken cancellationToken) =>
        recipes.SaveAsync(recipeId, input, cancellationToken);

    public Task<OperationResult<AdminRecipeServiceModel>> PublishAsync(
        Guid recipeId, int version, CancellationToken cancellationToken) =>
        recipes.PublishAsync(recipeId, version, cancellationToken);

    public Task<OperationResult<AdminRecipeServiceModel>> ConfirmLineAsync(
        Guid recipeId, Guid lineId, ConfirmIngredientLineViewModel input, CancellationToken cancellationToken) =>
        recipes.ConfirmLineAsync(recipeId, lineId, input, cancellationToken);

    public Task<OperationResult<AdminLineReviewPageServiceModel>> ReviewQueueAsync(
        string? cursor, int? limit, CancellationToken cancellationToken) =>
        recipes.ReviewQueueAsync(cursor, limit, cancellationToken);
}

internal sealed class RecipeTagFacade(
    IRecipeTagBusiness tags,
    ITagRefreshSweepBusiness refreshes,
    ICurrentCaller caller,
    IAdminAuditFacade audit) : IRecipeTagFacade
{
    public Task<OperationResult<AdminRecipeServiceModel>> SetAsync(
        Guid recipeId, string tag, SetRecipeTagViewModel input, CancellationToken cancellationToken) =>
        tags.SetAsync(recipeId, tag, input, Guid.TryParse(caller.AccountId, out var moderator) ? moderator : null, cancellationToken);

    /// <summary>
    /// The recipe's tag actions, read out of the admin audit log (RP.3.1), which took these rows over from RP.1.9's
    /// interim record. Facade to facade, as module traffic inside a service is (<c>.claude/rules/backend.md</c>):
    /// the log's table is the platform's and no repository of Recipes' reads it.
    /// </summary>
    public async Task<OperationResult<IReadOnlyList<RecipeTagAuditServiceModel>>> AuditAsync(
        Guid recipeId, CancellationToken cancellationToken)
    {
        // Business says whether staff may read this recipe at all; an unknown one is a 404 before the log is asked.
        var exists = await tags.ExistsAsync(recipeId, cancellationToken).ConfigureAwait(false);
        if (!exists.Succeeded)
        {
            return exists.Error;
        }

        var page = await audit.ReadAsync(
            new AdminAuditQuery(
                Subject: AdminAuditActions.Subjects.Tag,
                SubjectId: recipeId,
                Limit: AdminAuditPolicy.MaxPageSize),
            cancellationToken).ConfigureAwait(false);

        return page.Succeeded
            ? (OperationResult<IReadOnlyList<RecipeTagAuditServiceModel>>)page.Value.Items.Select(RecipeMapping.ToAudit).ToList()
            : page.Error;
    }

    public Task<int> SweepTagRefreshesAsync(CancellationToken cancellationToken) =>
        refreshes.SweepAsync(cancellationToken);
}

internal sealed class RecipePictureFacade(IRecipePictureProjectionBusiness pictures) : IRecipePictureFacade
{
    public Task<bool> ApplyReadyPictureAsync(
        MediaReadyV1 picture, DateTimeOffset occurredAt, CancellationToken cancellationToken) =>
        pictures.ApplyAsync(picture, occurredAt, cancellationToken);
}

internal sealed class RecipeTaxonomyFacade(ITaxonomyProjectionBusiness taxonomy) : IRecipeTaxonomyFacade
{
    public Task<(TermApplication Outcome, string? Problem)> ApplyTermAsync(TaxonomyTermChangedV1 term, CancellationToken cancellationToken) =>
        taxonomy.ApplyAsync(term, cancellationToken);

    public Task<int> BackfillAsync(CancellationToken cancellationToken) => taxonomy.BackfillAsync(cancellationToken);

    public Task<int> SweepMergesAsync(CancellationToken cancellationToken) => taxonomy.SweepMergesAsync(cancellationToken);
}

internal sealed class RecipeIngredientFacade(IIngredientProjectionBusiness ingredients, ILineParseSweepBusiness sweep)
    : IRecipeIngredientFacade
{
    public Task<int> SweepLinesAsync(CancellationToken cancellationToken) => sweep.SweepAsync(cancellationToken);

    public Task<(IngredientApplication Outcome, string? Problem)> ApplyIngredientAsync(
        IngredientChangedV1 ingredient, CancellationToken cancellationToken) =>
        ingredients.ApplyAsync(ingredient, cancellationToken);

    public Task<int> BackfillAsync(CancellationToken cancellationToken) => ingredients.BackfillAsync(cancellationToken);
}

internal sealed class RecipeModerationFacade(IRecipeModerationBusiness moderation) : IRecipeModerationFacade
{
    public Task<ModerationApplication> ApplyAsync(ModerationDecidedV1 decision, CancellationToken cancellationToken) =>
        moderation.ApplyAsync(decision, cancellationToken);
}

internal sealed class RecipeTestKitchenFacade(IRecipeTestKitchenBusiness kitchen) : IRecipeTestKitchenFacade
{
    public Task<TestKitchenApplication> ApplyAsync(RecipeTestedV1 verdict, CancellationToken cancellationToken) =>
        kitchen.ApplyAsync(verdict, cancellationToken);

    public Task<RecipeTestSubjectV1?> DescribeAsync(Guid recipeId, CancellationToken cancellationToken) =>
        kitchen.DescribeAsync(recipeId, cancellationToken);

    public Task<RecipeTestSubjectV1?> DescribeBySlugAsync(string slug, CancellationToken cancellationToken) =>
        kitchen.DescribeAsync(slug, cancellationToken);

    public Task<TestKitchenApplication> SeedTestedAsync(
        Guid recipeId, string? notes, CancellationToken cancellationToken) =>
        kitchen.SeedTestedAsync(recipeId, notes, cancellationToken);
}

internal sealed class RecipeErasureFacade(IRecipeDataLayer recipes) : IRecipeErasureFacade
{
    public Task<int> EraseAccountAsync(string accountId, CancellationToken cancellationToken) =>
        Guid.TryParse(accountId, out var account)
            ? recipes.EraseAccountAsync(account, cancellationToken)

            // An account id the producer's outbox wrote is still checked to be one (.claude/rules/messaging.md).
            : throw new ArgumentException("Not an account id.", nameof(accountId));
}

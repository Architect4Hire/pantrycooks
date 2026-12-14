using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Community.Contracts;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain.Data;
using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Domain.Business;

/// <summary>
/// What a moderator's decision does to a recipe (RP.3.2, AD-02). The rules are
/// <c>.claude/rules/recipes.md</c>, "Sources and states": a recipe reaches <c>published</c> or <c>hidden</c> from
/// moderation and from nowhere else, and only the service that owns the recipe changes its state.
/// </summary>
internal interface IRecipeModerationBusiness
{
    /// <summary>
    /// Applies one decision. Answers what it did, so the consumer can say so without the message's own words.
    /// </summary>
    Task<ModerationApplication> ApplyAsync(ModerationDecidedV1 decision, CancellationToken cancellationToken);
}

internal sealed class RecipeModerationBusiness(IRecipeDataLayer recipes, IClock now) : IRecipeModerationBusiness
{
    /// <summary>The states a submitted recipe waits for moderation in.</summary>
    private static readonly string[] AwaitingModeration = [RecipeStatuses.Submitted, RecipeStatuses.InReview];

    public async Task<ModerationApplication> ApplyAsync(
        ModerationDecidedV1 decision, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);

        // A recipe's version starts at 0 and the editors' routes name it as it stands, so 0 is a version like any
        // other; a negative one is not.
        if (decision.SubjectId == Guid.Empty
            || decision.SubjectVersion < 0
            || !ModerationDecisions.All.Contains(decision.Decision, StringComparer.Ordinal))
        {
            return ModerationApplication.Unusable;
        }

        // Only this service's own items. A decision about a review or a photograph is Community's and another
        // service's; the subscription filters by event type, not by subject, so the check belongs here.
        if (!string.Equals(decision.SubjectService, RecipesService.Name, StringComparison.Ordinal)
            || !string.Equals(decision.Kind, ModerationKinds.RecipeSubmission, StringComparison.Ordinal))
        {
            return ModerationApplication.NothingToDo;
        }

        var recipe = await recipes.FindForEditorAsync(decision.SubjectId, cancellationToken).ConfigureAwait(false);
        if (recipe is null)
        {
            // Gone, or a private copy that is never public whatever a message says (PC-136).
            return ModerationApplication.NothingToDo;
        }

        // The decision was made about one version of the recipe. If it has changed since, it is not published or
        // hidden on the strength of a reading of what it used to say: the author submits it again.
        if (recipe.Version != decision.SubjectVersion)
        {
            return ModerationApplication.NothingToDo;
        }

        return decision.Decision switch
        {
            ModerationDecisions.Approved => await PublishAsync(recipe, cancellationToken).ConfigureAwait(false),
            ModerationDecisions.Rejected => await HideAsync(recipe, cancellationToken).ConfigureAwait(false),
            _ => await ReturnAsync(recipe, cancellationToken).ConfigureAwait(false),
        };
    }

    private async Task<ModerationApplication> PublishAsync(RecipeRecord recipe, CancellationToken cancellationToken)
    {
        if (recipe.Status == RecipeStatuses.Published)
        {
            // Already as the decision asks. Nothing moves — not the version, not the date it became public.
            return ModerationApplication.NothingToDo;
        }

        if (!AwaitingModeration.Contains(recipe.Status, StringComparer.Ordinal))
        {
            // A draft, a hidden or a retired recipe is not published by a decision about a submission.
            return ModerationApplication.NothingToDo;
        }

        // Set once: a later decision does not move the date the recipe first became public.
        var publishedAt = recipe.PublishedAt ?? now.UtcNow;

        var recorded = new AdminAuditEntryDraft(
            AdminAuditActions.RecipeModerationPublished,
            AdminAuditSubject.Of(recipe.Id, recipe.Slug),
            From: recipe.Status,
            To: RecipeStatuses.Published);

        return await recipes.ApplyModerationAsync(
                recipe.Id, recipe.Version, RecipeStatuses.Published, publishedAt, leavingThePublic: false, recorded,
                cancellationToken)
            .ConfigureAwait(false)
            ? ModerationApplication.Published
            : ModerationApplication.NothingToDo;
    }

    private async Task<ModerationApplication> HideAsync(RecipeRecord recipe, CancellationToken cancellationToken)
    {
        if (recipe.Status == RecipeStatuses.Hidden)
        {
            return ModerationApplication.NothingToDo;
        }

        // A refusal takes down what is public and keeps out what is waiting, and does nothing else: a draft nobody
        // submitted is not hidden by a decision about a submission, and a recipe an editor retired for good is not
        // reopened by moderation (PC-267).
        if (!AwaitingModeration.Contains(recipe.Status, StringComparer.Ordinal)
            && recipe.Status != RecipeStatuses.Published)
        {
            return ModerationApplication.NothingToDo;
        }

        var recorded = new AdminAuditEntryDraft(
            AdminAuditActions.RecipeModerationHidden,
            AdminAuditSubject.Of(recipe.Id, recipe.Slug),
            From: recipe.Status,
            To: RecipeStatuses.Hidden);

        // A recipe that was public has to be taken out of every consumer's copy; one that never was has nothing to
        // take out, and the event is not published for it.
        var wasPublic = recipe.Status == RecipeStatuses.Published;

        return await recipes.ApplyModerationAsync(
                recipe.Id, recipe.Version, RecipeStatuses.Hidden, publishedAt: null, leavingThePublic: wasPublic,
                recorded, cancellationToken)
            .ConfigureAwait(false)
            ? ModerationApplication.Hidden
            : ModerationApplication.NothingToDo;
    }

    private async Task<ModerationApplication> ReturnAsync(RecipeRecord recipe, CancellationToken cancellationToken)
    {
        if (!AwaitingModeration.Contains(recipe.Status, StringComparer.Ordinal))
        {
            // Changes are asked of something waiting to be judged. A published recipe is taken down, not sent back.
            return ModerationApplication.NothingToDo;
        }

        var recorded = new AdminAuditEntryDraft(
            AdminAuditActions.RecipeModerationReturned,
            AdminAuditSubject.Of(recipe.Id, recipe.Slug),
            From: recipe.Status,
            To: RecipeStatuses.Draft);

        return await recipes.ApplyModerationAsync(
                recipe.Id, recipe.Version, RecipeStatuses.Draft, publishedAt: null, leavingThePublic: false, recorded,
                cancellationToken)
            .ConfigureAwait(false)
            ? ModerationApplication.Returned
            : ModerationApplication.NothingToDo;
    }
}

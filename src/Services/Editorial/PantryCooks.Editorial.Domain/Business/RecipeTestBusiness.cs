using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Editorial.Domain.Data;
using PantryCooks.Editorial.Domain.Gateways.Recipes;
using PantryCooks.Editorial.Domain.Managers.TestKitchen;
using PantryCooks.Editorial.Domain.Managers.Workflow;

namespace PantryCooks.Editorial.Domain.Business;

/// <summary>
/// The test kitchen's verdict on a recipe (ED-01, RP.4.2): what may be recorded, who may record it, and which
/// recipes are tested at all.
/// </summary>
/// <remarks>
/// <para>
/// <b>Only the test kitchen records a verdict.</b> The desk is readable to all four roles, as every other part of it
/// is (PC-367) — an editor looking at an article wants to know whether the kitchen has cooked the recipe it links
/// to — but the mark and the notes are the fourth role's alone, which is the work RP.4.1 left it without. Every read
/// answers <c>editable</c>, so no page reasons about roles.
/// </para>
/// <para>
/// <b>Only an editorial recipe is tested</b> (ED-01). A community recipe, a syndicated one and an AI-adapted one
/// never carry the mark: the test kitchen tests what PantryCooks' own editors wrote, and AI never passes for tested
/// (<c>.claude/rules/ai.md</c>). A source never changes, so that refusal is <c>unprocessable</c> and not a conflict.
/// </para>
/// <para>
/// <b>Recipes decides again.</b> What is checked here is checked once more where the verdict lands, because a
/// service never changes another's state on the strength of a message (<c>.claude/rules/messaging.md</c>,
/// "Consuming"). The point of checking here is that a tester is told, rather than left looking at a verdict nothing
/// ever acted on.
/// </para>
/// </remarks>
internal interface IRecipeTestBusiness
{
    /// <summary>One page of the kitchen's verdicts, newest change first.</summary>
    Task<OperationResult<RecipeTestDeskServiceModel>> ListAsync(
        EditorialActor actor, string? state, string? cursor, int? limit, CancellationToken cancellationToken);

    /// <summary>One recipe's verdict.</summary>
    Task<OperationResult<RecipeTestServiceModel>> GetAsync(
        EditorialActor actor, Guid recipeId, CancellationToken cancellationToken);

    /// <summary>
    /// Which recipe a slug names, read from Recipes, with the verdict the kitchen has already recorded about it.
    /// </summary>
    Task<OperationResult<RecipeTestSubjectServiceModel>> FindRecipeAsync(
        EditorialActor actor, string slug, CancellationToken cancellationToken);

    /// <summary>Records the kitchen's verdict about a recipe, from the version the caller read.</summary>
    Task<OperationResult<RecipeTestServiceModel>> RecordAsync(
        EditorialActor actor, Guid recipeId, RecordRecipeTestViewModel input, CancellationToken cancellationToken);

    /// <summary>Withdraws it, from the version the caller read.</summary>
    Task<OperationResult<RecipeTestServiceModel>> WithdrawAsync(
        EditorialActor actor, Guid recipeId, int version, CancellationToken cancellationToken);
}

internal sealed class RecipeTestBusiness(
    IRecipeTestDataLayer tests, IRecipeSubjectGateway recipes) : IRecipeTestBusiness
{
    /// <summary>The one source the test kitchen tests (ED-01): PantryCooks' own editorial recipes.</summary>
    private const string Testable = "editorial";

    public async Task<OperationResult<RecipeTestDeskServiceModel>> ListAsync(
        EditorialActor actor, string? state, string? cursor, int? limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);

        if (state is not null && !RecipeTestStates.All.Contains(state, StringComparer.Ordinal))
        {
            return OperationError.ForField(
                EditorialErrorCodes.DeskInvalid,
                "The test kitchen does not hold that state.",
                "state",
                $"Ask for one of: {string.Join(", ", RecipeTestStates.All)}.");
        }

        if (limit is { } size && (size < 1 || size > EditorialPaging.MaxPageSize))
        {
            return OperationError.ForField(
                EditorialErrorCodes.DeskInvalid,
                "That is not a page size.",
                "limit",
                $"Ask for between 1 and {EditorialPaging.MaxPageSize}.");
        }

        (DateTimeOffset At, Guid Id)? after = null;
        if (!string.IsNullOrWhiteSpace(cursor))
        {
            after = EditorialCursor.Read(cursor);
            if (after is null)
            {
                return OperationError.ForField(
                    EditorialErrorCodes.CursorInvalid,
                    "That is not a cursor this page wrote.",
                    "cursor",
                    "Leave it out to read from the start.");
            }
        }

        var take = limit ?? EditorialPaging.DefaultPageSize;
        var (page, more) = await tests.PageAsync(state, after, take, cancellationToken).ConfigureAwait(false);

        return new RecipeTestDeskServiceModel(
            [.. page.Select(test => Describe(test, actor))],
            more ? EditorialCursor.Write(page[^1].UpdatedAt, page[^1].RecipeId) : null);
    }

    public async Task<OperationResult<RecipeTestServiceModel>> GetAsync(
        EditorialActor actor, Guid recipeId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);

        return await tests.ReadAsync(recipeId, cancellationToken).ConfigureAwait(false) is { } test
            ? Describe(test, actor)
            : NotFound();
    }

    public async Task<OperationResult<RecipeTestSubjectServiceModel>> FindRecipeAsync(
        EditorialActor actor, string slug, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);

        var subject = await ReadRecipeAsync(
            ct => recipes.FindBySlugAsync(slug, ct), cancellationToken).ConfigureAwait(false);

        if (subject.Error is { } refusal)
        {
            return refusal;
        }

        var recipe = subject.Recipe!;
        var test = await tests.ReadAsync(recipe.RecipeId, cancellationToken).ConfigureAwait(false);

        return new RecipeTestSubjectServiceModel(
            recipe.RecipeId,
            recipe.Title,
            recipe.Slug,
            recipe.Status,
            test is null ? null : Describe(test, actor),
            Editable: MayWrite(actor) is null,
            MarkedAt: recipe.TestedAt);
    }

    public async Task<OperationResult<RecipeTestServiceModel>> RecordAsync(
        EditorialActor actor, Guid recipeId, RecordRecipeTestViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(input);

        if (MayWrite(actor) is { } notTheirs)
        {
            return notTheirs;
        }

        var notes = Trimmed(input.Notes);

        if (notes is { Length: > RecipeTestLengths.Notes })
        {
            return OperationError.ForField(
                RecipeTestErrorCodes.Invalid,
                "Those notes are longer than the desk holds.",
                "notes",
                $"Keep them to {RecipeTestLengths.Notes} characters.");
        }

        // Which recipe this is, read from the service that owns it. The title and the slug this answers are copied
        // onto the verdict for the desk's own list; the recipe page reads its title from Recipes.
        var subject = await ReadRecipeAsync(
            ct => recipes.FindAsync(recipeId, ct), cancellationToken).ConfigureAwait(false);

        if (subject.Error is { } refusal)
        {
            return refusal;
        }

        var recipe = subject.Recipe!;

        var written = await tests.RecordAsync(
            recipe.RecipeId,
            input.Version,
            recipe.Title,
            recipe.Slug,
            notes,
            actor.AccountId,
            new AdminAuditEntryDraft(
                AdminAuditActions.RecipeTestRecorded,
                AdminAuditSubject.Of(recipe.RecipeId, recipe.Slug),
                To: RecipeTestStates.Tested),
            cancellationToken).ConfigureAwait(false);

        return written.Outcome is RecipeTestWriteOutcome.Written
            ? Describe(written.Test!, actor)
            : Refused(written.Outcome);
    }

    public async Task<OperationResult<RecipeTestServiceModel>> WithdrawAsync(
        EditorialActor actor, Guid recipeId, int version, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);

        if (MayWrite(actor) is { } notTheirs)
        {
            return notTheirs;
        }

        if (await tests.ReadAsync(recipeId, cancellationToken).ConfigureAwait(false) is not { } existing)
        {
            return NotFound();
        }

        if (existing.TestedAt is null)
        {
            // Already withdrawn. Nothing to write, so nothing moves — not the version, and no second event telling
            // Recipes to take off a mark it has not carried since the first one.
            return Describe(existing, actor);
        }

        // No read of Recipes here: taking a verdict back needs no fact about the recipe, and a kitchen that has
        // changed its mind must not be held up because another service is down.
        var written = await tests.WithdrawAsync(
            recipeId,
            version,
            actor.AccountId,
            new AdminAuditEntryDraft(
                AdminAuditActions.RecipeTestWithdrawn,
                AdminAuditSubject.Of(recipeId, existing.RecipeSlug),
                From: RecipeTestStates.Tested,
                To: RecipeTestStates.Withdrawn),
            cancellationToken).ConfigureAwait(false);

        return written.Outcome is RecipeTestWriteOutcome.Written
            ? Describe(written.Test!, actor)
            : Refused(written.Outcome);
    }

    /// <summary>
    /// The recipe <paramref name="read"/> names, or the refusal a caller reads. One hop to Recipes, and the
    /// refusals are the same words whichever way the recipe is not one this desk acts on.
    /// </summary>
    private async Task<(RecipeSubject? Recipe, OperationError? Error)> ReadRecipeAsync(
        Func<CancellationToken, Task<RecipeSubject?>> read, CancellationToken cancellationToken)
    {
        RecipeSubject? recipe;

        try
        {
            recipe = await read(cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            // Recipes is down or refused. Nothing is written, and the caller is told to try again rather than given
            // a verdict about a recipe nobody could name.
            return (null, OperationError.Of(
                RecipeTestErrorCodes.RecipesUnavailable,
                "The recipe library could not be reached, so the desk cannot say which recipe this is. Nothing was written."));
        }
        catch (System.Text.Json.JsonException)
        {
            // Recipes answered with something this build cannot read. Not a 500: nothing is written, and the one
            // thing a tester can usefully do is ask again.
            return (null, OperationError.Of(
                RecipeTestErrorCodes.RecipesUnavailable,
                "The recipe library answered with something the desk could not read. Nothing was written."));
        }
        catch (TaskCanceledException)
        {
            return (null, OperationError.Of(
                RecipeTestErrorCodes.RecipesUnavailable,
                "The recipe library did not answer in time, so the desk cannot say which recipe this is. Nothing was written."));
        }

        if (recipe is null)
        {
            // An unknown slug and an account's own private copy answer alike (PC-136): a desk that told them apart
            // would say which recipes exist.
            return (null, OperationError.Of(
                RecipeTestErrorCodes.RecipeNotFound, "There is no such recipe."));
        }

        return string.Equals(recipe.Source, Testable, StringComparison.Ordinal)
            ? (recipe, null)
            : (null, OperationError.Of(
                RecipeTestErrorCodes.NotTestable,
                $"A recipe from '{recipe.Source}' is not one the test kitchen marks tested. Only our own editorial recipes are."));
    }

    /// <summary>Whether this caller may record or withdraw a verdict: the test kitchen's alone.</summary>
    private static OperationError? MayWrite(EditorialActor actor) =>
        actor.Holds(EditorialRoles.TestKitchen)
            ? null
            : OperationError.Of(
                EditorialErrorCodes.NotTheirs,
                "Marking a recipe tested is the test kitchen's.");

    private static RecipeTestServiceModel Describe(RecipeTest test, EditorialActor actor) => new(
        test.RecipeId,
        test.RecipeTitle,
        test.RecipeSlug,
        test.TestedAt is null ? RecipeTestStates.Withdrawn : RecipeTestStates.Tested,
        test.TestedAt,
        test.Notes,
        test.TesterAccountId,
        test.UpdatedAt,
        test.Version,
        Editable: MayWrite(actor) is null);

    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static OperationError NotFound() => OperationError.Of(
        RecipeTestErrorCodes.NotFound, "The test kitchen has recorded nothing about that recipe.");

    private static OperationError Refused(RecipeTestWriteOutcome outcome) => outcome switch
    {
        RecipeTestWriteOutcome.NotFound => NotFound(),

        _ => OperationError.ForField(
            RecipeTestErrorCodes.Stale,
            "Somebody else changed this verdict while you were reading it. Nothing was written.",
            "version",
            "Read it again and record from where it is now."),
    };
}

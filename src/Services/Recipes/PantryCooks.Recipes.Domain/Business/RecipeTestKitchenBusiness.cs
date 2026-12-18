using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Editorial.Contracts;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain.Data;
using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Domain.Business;

/// <summary>
/// The test kitchen's verdict on a recipe, as Recipes applies it (ED-01, RP.4.2). Editorial records the verdict and
/// publishes it; the recipe's own mark is Recipes', because only the service that owns a thing changes it
/// (<c>.claude/rules/services.md</c>, "Communication").
/// </summary>
/// <remarks>
/// <para>
/// <b>Only an editorial recipe is ever tested</b> (RC-10, ED-01). Editorial checks that too, so a tester is refused
/// to their face; this is the check that counts, because an id in a message is trusted only because the producer's
/// outbox wrote it and is still checked against what Recipes holds (<c>.claude/rules/messaging.md</c>, "Consuming").
/// AI never passes for tested, and neither does anybody else's recipe.
/// </para>
/// <para>
/// <b>Idempotent beyond the inbox.</b> A verdict whose revision is not newer than the one in effect writes nothing,
/// which is what makes a duplicate or an out-of-order delivery harmless: a withdrawal arriving after the test that
/// replaced it must not take a live badge down.
/// </para>
/// </remarks>
internal interface IRecipeTestKitchenBusiness
{
    /// <summary>Applies one verdict and answers what it did.</summary>
    Task<TestKitchenApplication> ApplyAsync(RecipeTestedV1 verdict, CancellationToken cancellationToken);

    /// <summary>
    /// Which recipe an id names, for the desk that records the kitchen's verdict about it. Null for a recipe nobody
    /// has and for an account's own private copy alike (PC-136).
    /// </summary>
    Task<RecipeTestSubjectV1?> DescribeAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>The same, by a slug the recipe holds now or used to hold.</summary>
    Task<RecipeTestSubjectV1?> DescribeAsync(string slug, CancellationToken cancellationToken);

    /// <summary>
    /// The development sample library's own mark, at revision 0, which every verdict Editorial publishes supersedes.
    /// </summary>
    Task<TestKitchenApplication> SeedTestedAsync(Guid recipeId, string? notes, CancellationToken cancellationToken);
}

internal sealed class RecipeTestKitchenBusiness(IRecipeDataLayer recipes, IClock clock) : IRecipeTestKitchenBusiness
{
    public async Task<TestKitchenApplication> ApplyAsync(
        RecipeTestedV1 verdict, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(verdict);

        // A verdict's revision starts at 1 and rises; 0 means the producer sent no revision at all, and a message
        // with no recipe names nothing. Revision 0 is reachable only through SeedTestedAsync, which is this service's
        // own mark and never a message.
        if (verdict.RecipeId == Guid.Empty || verdict.Revision < 1)
        {
            return TestKitchenApplication.Unusable;
        }

        return await WriteAsync(
            verdict.RecipeId, verdict.Revision, verdict.TestedAt, verdict.Notes, cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<TestKitchenApplication> SeedTestedAsync(
        Guid recipeId, string? notes, CancellationToken cancellationToken) =>
        // Revision 0 says "this service's own mark, with no verdict behind it": the row is written whatever is there,
        // and Editorial's first verdict — revision 1 — is newer than it and applies.
        WriteAsync(recipeId, 0, clock.UtcNow, notes, cancellationToken);

    private async Task<TestKitchenApplication> WriteAsync(
        Guid recipeId, long revision, DateTimeOffset? testedAt, string? notes, CancellationToken cancellationToken)
    {
        var recipe = await recipes.FindForEditorAsync(recipeId, cancellationToken).ConfigureAwait(false);

        if (recipe is null)
        {
            // Gone, or a private copy that is nobody's but its account's (PC-136).
            return TestKitchenApplication.NothingToDo;
        }

        // The test kitchen tests what PantryCooks' own editors wrote (ED-01). A source never changes, so a verdict
        // about anything else is never going to apply, however often it is delivered.
        if (recipe.Source != RecipeSources.Testable)
        {
            return TestKitchenApplication.NothingToDo;
        }

        var tested = testedAt is not null;
        var words = tested ? notes : null;

        // What to record, given what the row turns out to have said. The words and the action are this Business's;
        // which of them holds is the write's own transaction to see, because the read above it could describe a state
        // another verdict has since left (`.claude/rules/backend.md`).
        AdminAuditEntryDraft Recorded(TestKitchenWrite written) => new(
            written is TestKitchenWrite.Cleared
                ? AdminAuditActions.RecipeTestKitchenCleared
                : AdminAuditActions.RecipeTestKitchenSet,
            AdminAuditSubject.Of(recipe.Id, recipe.Slug),
            From: written is TestKitchenWrite.Marked ? NotTested : Tested,
            To: written is TestKitchenWrite.Cleared ? NotTested : Tested);

        var written = await recipes
            .ApplyTestKitchenAsync(recipe.Id, revision, testedAt, words, Recorded, cancellationToken)
            .ConfigureAwait(false);

        return written switch
        {
            TestKitchenWrite.Marked => TestKitchenApplication.Marked,
            TestKitchenWrite.Cleared => TestKitchenApplication.Cleared,
            TestKitchenWrite.Rewritten => TestKitchenApplication.Rewritten,
            TestKitchenWrite.Unchanged => TestKitchenApplication.Unchanged,

            // A verdict no newer than the one in effect: a duplicate delivery, or one overtaken by a later verdict
            // that has already been applied.
            _ => TestKitchenApplication.NothingToDo,
        };
    }

    public async Task<RecipeTestSubjectV1?> DescribeAsync(Guid recipeId, CancellationToken cancellationToken) =>
        Describe(await recipes.FindForEditorAsync(recipeId, cancellationToken).ConfigureAwait(false));

    public async Task<RecipeTestSubjectV1?> DescribeAsync(string slug, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(slug))
        {
            return null;
        }

        // Every slug a recipe has ever had is a row, so a tester who copied an address the recipe has since left
        // still finds it (PC-98).
        if (await recipes.FindSlugAsync(slug.Trim(), cancellationToken).ConfigureAwait(false) is not { } owner)
        {
            return null;
        }

        return await DescribeAsync(owner.RecipeId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The words the audit log reads the test kitchen's mark by.</summary>
    private const string Tested = "tested";

    private const string NotTested = "not-tested";

    private static RecipeTestSubjectV1? Describe(RecipeRecord? recipe) =>
        recipe is null
            ? null
            : new RecipeTestSubjectV1(
                recipe.Id, recipe.Title, recipe.Slug, recipe.Source, recipe.Status, recipe.TestedAt);
}

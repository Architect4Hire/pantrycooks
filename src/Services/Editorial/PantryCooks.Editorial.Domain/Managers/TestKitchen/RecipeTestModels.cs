using PantryCooks.BuildingBlocks.Problems;

namespace PantryCooks.Editorial.Domain.Managers.TestKitchen;

/// <summary>
/// Where a recipe stands with the test kitchen (ED-01, RP.4.2). Two answers and no workflow: a verdict is a fact
/// about somebody else's page, not a piece of content on its way to publication.
/// </summary>
public static class RecipeTestStates
{
    /// <summary>The kitchen has cooked it and the recipe carries the mark.</summary>
    public const string Tested = "tested";

    /// <summary>
    /// The kitchen has taken the verdict back. The row stays, so the next verdict is newer than this one; the recipe
    /// carries no mark and shows no notes.
    /// </summary>
    public const string Withdrawn = "withdrawn";

    public static IReadOnlyList<string> All { get; } = [Tested, Withdrawn];
}

/// <summary>
/// What recording a test takes (<c>PUT /api/v1/admin/cms/recipe-tests/{recipeId}</c>, ED-01, RP.4.2). The tester is
/// the session's account and the date is the server's; neither is ever a request field.
/// </summary>
/// <param name="Version">
/// The <c>version</c> the caller read the verdict at, and <b>0</b> for a recipe the kitchen has never recorded
/// anything about. A 0 against a verdict that exists is a stale write, as any other wrong version is.
/// </param>
/// <param name="Notes">
/// What the kitchen found, or null for the mark on its own. Advice about cooking it: never a claim that the dish is
/// safe, suitable for a diet or free of an allergen, which no part of PantryCooks makes (<c>.claude/rules/ai.md</c>,
/// <c>.claude/rules/recipes.md</c>).
/// </param>
public sealed record RecordRecipeTestViewModel(int Version, string? Notes);

/// <summary>One recipe's verdict, as the desk reads it (ED-01, RP.4.2).</summary>
/// <param name="RecipeId">The recipe, as Recipes names it.</param>
/// <param name="RecipeTitle">
/// Its title as Recipes answered it when the verdict was last recorded. A copy for this list; the recipe's own page
/// reads its title from Recipes.
/// </param>
/// <param name="RecipeSlug">Its slug likewise — what the desk links to.</param>
/// <param name="State">One of <see cref="RecipeTestStates"/>, worked out by the server from the date.</param>
/// <param name="TestedAt">When the kitchen marked it tested, or null once the verdict is withdrawn.</param>
/// <param name="Notes">What the kitchen found, or null. Untrusted text.</param>
/// <param name="TesterAccountId">Who last recorded it, or null once that account is gone.</param>
/// <param name="UpdatedAt">When it last changed.</param>
/// <param name="Version">What the next write must name.</param>
/// <param name="Editable">
/// Whether this caller may record or withdraw it — the test kitchen's alone. The server answers it, so no page
/// reasons about roles (<c>.claude/rules/frontend.md</c>).
/// </param>
public sealed record RecipeTestServiceModel(
    Guid RecipeId,
    string RecipeTitle,
    string RecipeSlug,
    string State,
    DateTimeOffset? TestedAt,
    string? Notes,
    Guid? TesterAccountId,
    DateTimeOffset UpdatedAt,
    int Version,
    bool Editable);

/// <summary>
/// One recipe the kitchen may test, looked up by the slug on its page
/// (<c>GET /api/v1/admin/cms/recipe-tests/recipes/{slug}</c>, ED-01, RP.4.2), with the verdict it already carries.
/// </summary>
/// <remarks>
/// Read from Recipes, which owns it: the one synchronous hop <c>.claude/rules/services.md</c> allows, made when
/// somebody asks and never on a list.
/// </remarks>
/// <param name="RecipeId">The recipe, as Recipes names it.</param>
/// <param name="Title">Its title, as Recipes answers it now.</param>
/// <param name="Slug">The slug it is read at now, which a redirect may have brought the caller to.</param>
/// <param name="Status">Where it is: a draft, published, hidden or retired. Recipes' word, drawn and not judged.</param>
/// <param name="Test">The verdict the kitchen has already recorded about it, or null.</param>
/// <param name="MarkedAt">
/// When the recipe already carries the test kitchen's mark, as Recipes holds it, or null. A recipe can carry one
/// with no verdict of this desk's behind it — one RP.1.7's interim route left, or the development library's — and a
/// desk that showed it as untested would be telling a tester the opposite of what every reader sees.
/// </param>
/// <param name="Editable">
/// Whether this caller may record a verdict about it — the test kitchen's alone. Answered here as well as on a
/// verdict, so a page asking about a recipe nothing has been said about still has the server's answer rather than a
/// guess of its own.
/// </param>
public sealed record RecipeTestSubjectServiceModel(
    Guid RecipeId,
    string Title,
    string Slug,
    string Status,
    RecipeTestServiceModel? Test,
    bool Editable,
    DateTimeOffset? MarkedAt);

/// <summary>One page of the test kitchen's verdicts, newest change first.</summary>
/// <param name="Tests">The page.</param>
/// <param name="NextCursor">Where to read on, or null at the end.</param>
public sealed record RecipeTestDeskServiceModel(
    IReadOnlyList<RecipeTestServiceModel> Tests, string? NextCursor);

/// <summary>How the test kitchen's routes refuse (<c>.claude/rules/api-contract.md</c>, "Shapes").</summary>
public static class RecipeTestErrorCodes
{
    /// <summary>The kitchen has recorded nothing about that recipe.</summary>
    public const string NotFound = "editorial.recipe-test.not_found";

    /// <summary>
    /// Recipes has no recipe at that slug, or it is one no member of staff may read — an account's own private copy
    /// (PC-136). One answer for both, so the desk cannot be used to find out what exists.
    /// </summary>
    public const string RecipeNotFound = "editorial.recipe-test.recipe.not_found";

    /// <summary>
    /// The recipe is not one the test kitchen tests. Only PantryCooks' own editorial recipes are (ED-01): a
    /// community recipe, a syndicated one and an AI-adapted one never carry the mark, and a source never changes, so
    /// waiting and asking again would answer the same.
    /// </summary>
    public const string NotTestable = "editorial.recipe-test.not_testable.unprocessable";

    /// <summary>The verdict itself cannot be written: notes longer than the desk holds.</summary>
    public const string Invalid = "editorial.recipe-test.invalid";

    /// <summary>
    /// The verdict changed while the caller was reading it: another tester recorded or withdrew it. Nothing was
    /// written; read it again.
    /// </summary>
    [RetryAdvice(ProblemRetry.Reread)]
    public const string Stale = "editorial.recipe-test.stale.conflict";

    /// <summary>
    /// Recipes could not be reached, so the desk cannot say which recipe this is. Nothing was written, and waiting
    /// and asking again is the one thing that helps — which is what <c>later</c> says.
    /// </summary>
    [RetryAdvice(ProblemRetry.Later)]
    public const string RecipesUnavailable = "editorial.recipe-test.recipes.unavailable";
}

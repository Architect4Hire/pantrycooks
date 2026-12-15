using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Recipes.Domain.Facade;
using PantryCooks.Recipes.Domain.Managers.Assist;
using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Api.Controllers;

/// <summary>
/// The signed-in account's own recipes (<c>/api/v1/me/submissions</c>, routed to Recipes by the gateway on the
/// account limit; CM-01, RP.3.5): the guided form's reads and writes, and sending one for moderation.
/// </summary>
/// <remarks>
/// <para>
/// Every route is the session's account's. The author is never a field, a query parameter or a header, and a
/// service token is refused: no service writes a person's recipe for them
/// (<c>.claude/rules/tenancy.md</c>, "Resolution"). A recipe this account did not write answers exactly as one that
/// does not exist.
/// </para>
/// <para>
/// <b>Nothing here publishes anything.</b> A recipe sent from here becomes <c>submitted</c> and
/// <c>Recipes.RecipeSubmitted.v1</c> goes to the outbox; it reaches <c>published</c> only on Community's
/// <c>ModerationDecided</c> (RP.3.2, <c>.claude/rules/recipes.md</c>). There is no route here that could make
/// anything public, which is what makes the restriction a property of the API rather than a rule to remember.
/// </para>
/// <para>
/// There is no <c>slug</c> anywhere in these routes: a submission's slug is taken from its title by the server and
/// the author neither chooses it nor is shown it until the recipe has a public page (PC-306).
/// </para>
/// <para>
/// No <c>[OperationLimit]</c>: <c>LimitedOperation</c> does not exist yet, as every prompt since RP.0.8 has
/// recorded (<c>.claude/rules/backend.md</c>, "Limits"). The restriction's per-account rate limit is the allowance
/// counted from the account's own rows — how many drafts it has in hand and how many it has sent today (PC-307) —
/// over the gateway's <c>account</c> policy at the edge.
/// </para>
/// </remarks>
[ApiController]
[Route("api/v1/me/submissions")]
public sealed class SubmissionsController(
    IRecipeSubmissionFacade submissions, IRecipeAssistFacade assist) : ControllerBase
{
    /// <summary>
    /// The account's own submissions, the most recently changed first, a page at a time, with what it has left to
    /// send. <c>cursor</c> is the <c>nextCursor</c> of the page before.
    /// </summary>
    /// <remarks>
    /// Every state: a draft being written, one with the moderators, one that was published, and one that was
    /// refused. A refused submission says so here; the words the moderator wrote are Community's and are read from
    /// <c>/api/v1/me/moderation/decisions</c> (PC-305).
    /// </remarks>
    [HttpGet]
    [ProducesResponseType<SubmissionPageServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> List(
        [FromQuery] string? cursor, [FromQuery] int? limit, CancellationToken cancellationToken) =>
        Respond(await submissions.ListAsync(cursor, limit, cancellationToken));

    /// <summary>
    /// One of the account's own submissions, in any state, with the parse beside every ingredient line.
    /// </summary>
    [HttpGet("{recipeId:guid}")]
    [ProducesResponseType<SubmissionServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(Guid recipeId, CancellationToken cancellationToken) =>
        Respond(await submissions.GetAsync(recipeId, cancellationToken));

    /// <summary>
    /// Starts a recipe, as a draft. Its author is the signed-in account and its source is <c>community</c>; its
    /// slug is taken from its title.
    /// </summary>
    /// <remarks>
    /// A recipe created without <c>ingredientGroups</c> or <c>stepGroups</c> is created with one unnamed, empty
    /// group of each kind, so the form always has a group to write into (RC-03). A step cannot reference a line
    /// created in the same request, because that line has no id yet (PC-120).
    /// </remarks>
    /// <remarks>
    /// Refused with <c>recipes.submission.drafts.unprocessable</c> when the account already has as many unsent
    /// drafts as PantryCooks keeps for one account; the answer carries the caller's own figures and nobody else's,
    /// and says to finish or send one rather than to try later, because waiting frees nothing (PC-307).
    /// </remarks>
    /// <remarks>
    /// <b>No idempotency key.</b> <c>.claude/rules/api-contract.md</c> asks one of a retryable command, and
    /// <c>submit</c> is idempotent by state — sending a recipe already with the moderators changes nothing and
    /// answers the submission, so a lost answer costs nothing. <c>create</c> is not: a retry whose first answer was
    /// lost starts a second draft, which the author can see and which counts against their draft limit. The prompt
    /// that builds <c>LimitedOperation</c> wires <c>IdempotentCommandExecutor</c> onto both; until then this is the
    /// known cost, recorded rather than hidden (RP.3.5).
    /// </remarks>
    [HttpPost]
    [ProducesResponseType<SubmissionServiceModel>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> Create(CreateSubmissionViewModel input, CancellationToken cancellationToken)
    {
        var result = await submissions.CreateAsync(input, cancellationToken);

        return result.Succeeded
            ? CreatedAtAction(nameof(Get), new { recipeId = result.Value.Id }, result.Value)
            : this.ProblemFor(result.Error);
    }

    /// <summary>
    /// Saves the draft, from the version it was read at. Only a draft is saved: a recipe with the moderators, one
    /// that is published and one that was refused each answer
    /// <c>recipes.submission.not_editable.conflict</c>.
    /// </summary>
    /// <remarks>
    /// A <c>PUT</c>, so it replaces: the summary, the pictures, the times, the yield, the difficulty and the
    /// taxonomy terms are cleared by leaving them out. <b>Omitting <c>ingredientGroups</c> or <c>stepGroups</c>
    /// leaves the recipe's grouping, lines and steps exactly as they are</b>, and an explicit empty list clears
    /// them back to one unnamed empty group (PC-116) — the one exception, because what an omission would destroy
    /// cannot be put back.
    /// </remarks>
    /// <remarks>
    /// Every picture named must be one this account uploaded and Media has finished; one that is neither is refused
    /// with <c>recipes.recipe.picture_not_ready.conflict</c>, the same answer either way (PC-310). A step reference
    /// to a line this same save removes is dropped rather than left dangling, and the answer's <c>warnings</c> say
    /// so (PC-118).
    /// </remarks>
    [HttpPut("{recipeId:guid}")]
    [ProducesResponseType<SubmissionServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Save(
        Guid recipeId, SaveSubmissionViewModel input, CancellationToken cancellationToken) =>
        Respond(await submissions.SaveAsync(recipeId, input, cancellationToken));

    /// <summary>
    /// Sends the draft for moderation, from the version its author read: the recipe becomes <c>submitted</c> and
    /// the moderation queue is told. Sending one that is already with the moderators changes nothing and answers
    /// the submission.
    /// </summary>
    /// <remarks>
    /// A recipe with no ingredient lines, or with no steps, is refused with
    /// <c>recipes.submission.incomplete.unprocessable</c> under the part that is short: there would be nothing for a
    /// moderator to judge. An account that has sent as many recipes in the last day as PantryCooks takes is refused
    /// with <c>recipes.submission.allowance.exhausted</c>, whose answer says when it may send another: a rolling
    /// window, so the count falls when the oldest send in it ages out.
    /// </remarks>
    [HttpPost("{recipeId:guid}/submit")]
    [ProducesResponseType<SubmissionServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<IActionResult> Submit(
        Guid recipeId, SubmitRecipeViewModel input, CancellationToken cancellationToken) =>
        Respond(await submissions.SubmitAsync(recipeId, input, cancellationToken));

    /// <summary>
    /// What the parser makes of ingredient lines as their author types them: the preview the ingredients step shows
    /// beside each line. Writes nothing, and belongs to no recipe.
    /// </summary>
    /// <remarks>
    /// The same deterministic parser a save runs, against the same projection of Catalog's ingredients (RP.1.8), so
    /// the preview is what the save will store rather than a second opinion. Lines come back in the order they were
    /// sent; a blank line is read as blank rather than refused, because a form sends the line its author is halfway
    /// through.
    /// </remarks>
    [HttpPost("ingredient-lines/preview")]
    [ProducesResponseType<IngredientLinePreviewPageServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> PreviewLines(
        PreviewIngredientLinesViewModel input, CancellationToken cancellationToken) =>
        Respond(await submissions.PreviewLinesAsync(input, cancellationToken));

    /// <summary>
    /// What a model has proposed about this draft: the tags, the readings of the lines the parser was unsure of, and
    /// the nutrition estimate — each with where it stands and the words its generated label uses (AI-04, RP.3.6).
    /// </summary>
    /// <remarks>
    /// Always three, whether any was asked for or not, so the form draws the same three panels and reasons about no
    /// absences. Nothing here is on the recipe: a proposal reaches it only through <c>accept</c>.
    /// </remarks>
    [HttpGet("{recipeId:guid}/ai-help")]
    [ProducesResponseType<RecipeAssistServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Assist(Guid recipeId, CancellationToken cancellationToken) =>
        Respond(await assist.ReadAsync(recipeId, cancellationToken));

    /// <summary>
    /// Asks for the draft to be read over, from the version its author read: the work is written to the AI service's
    /// queue and the answers arrive by event, so this answers at once with the proposals as <c>requested</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Only a draft is read over. One with the moderators and one that is public each answer
    /// <c>recipes.assist.not_editable.conflict</c>: there is nothing to propose changes to that its author could
    /// take. Asking while an answer is still coming answers <c>recipes.assist.already_asked.conflict</c>, because a
    /// second ask would spend the account's AI allowance twice for one answer.
    /// </para>
    /// <para>
    /// A kind there is nothing to ask about comes back <c>unavailable</c> with Recipes' own reason rather than being
    /// asked for — no line waiting to be read, no serving count to divide by — so no allowance is spent on a question
    /// with no content in it. An account that has asked as many times in the last day as PantryCooks allows is
    /// refused with <c>recipes.assist.allowance.exhausted</c>, whose answer carries its own figures and nobody
    /// else's.
    /// </para>
    /// <para>
    /// The run is metered against this account's own AI allowance, because the help is theirs (RP.3.6).
    /// </para>
    /// </remarks>
    [HttpPost("{recipeId:guid}/ai-help")]
    [ProducesResponseType<RecipeAssistServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<IActionResult> AskForAssist(
        Guid recipeId, AskRecipeAssistViewModel input, CancellationToken cancellationToken) =>
        Respond(await assist.AskAsync(recipeId, input, cancellationToken));

    /// <summary>
    /// Takes one proposal onto the recipe, from the version its author read: the tags are appended to its taxonomy,
    /// the readings are confirmed onto their lines, and the estimate becomes the recipe's own.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>This is the only route that writes anything a model proposed</b>, and it is the author's own. A term that
    /// Catalog has retired since, one the recipe already has, and one that would take a facet past its limit are each
    /// left out rather than refusing the whole accept; so is a reading of a line that has changed or that a person
    /// has settled since.
    /// </para>
    /// <para>
    /// A confirmed reading is <em>the author's</em> reading, which is what <c>confirmed</c> has always meant
    /// (PC-145): the recipe's diet and allergen labels are then computed from the ingredient they confirmed, as they
    /// are from any other confirmed line.
    /// </para>
    /// </remarks>
    [HttpPost("{recipeId:guid}/ai-help/{kind}/accept")]
    [ProducesResponseType<RecipeAssistServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> AcceptAssist(
        Guid recipeId, string kind, AcceptRecipeAssistViewModel input, CancellationToken cancellationToken) =>
        Respond(await assist.AcceptAsync(recipeId, kind, input, cancellationToken));

    /// <summary>Puts one proposal aside. It writes nothing about the recipe, so it names no version.</summary>
    [HttpDelete("{recipeId:guid}/ai-help/{kind}")]
    [ProducesResponseType<RecipeAssistServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> DismissAssist(
        Guid recipeId, string kind, CancellationToken cancellationToken) =>
        Respond(await assist.DismissAsync(recipeId, kind, cancellationToken));

    private IActionResult Respond<T>(OperationResult<T> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
}

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Editorial.Domain.Facade;
using PantryCooks.Editorial.Domain.Managers.Articles;
using PantryCooks.Editorial.Domain.Managers.Workflow;

namespace PantryCooks.Editorial.Api.Controllers;

/// <summary>
/// The desk's articles (<c>/api/v1/admin/cms/articles</c>, ED-02, RP.4.4): an article's head and the blocks it is
/// built from.
/// </summary>
/// <remarks>
/// <para>
/// An article is created on the desk like every other piece (<c>POST /api/v1/admin/cms/items</c>), because a draft
/// article with nothing written in it is a real thing; what is here is its body. <b>Every move through the workflow
/// is taken on the desk's own transitions route</b>, and so is the byline: there is one state machine and one place
/// each is set (PC-363, PC-377).
/// </para>
/// <para>
/// A recipe block names a recipe's id and nothing else. The desk's editor picks one from Search's own search, so
/// the id is a recipe by construction; what a reader sees of it is read when the page renders.
/// </para>
/// </remarks>
[ApiController]
[Authorize(Roles = EditorialRoles.DeskPolicy)]
[Route("api/v1/admin/cms/articles")]
public sealed class ArticlesDeskController(IArticleDeskFacade articles) : ControllerBase
{
    /// <summary>One article, its body, the editor's last words, and what this caller may do to it next.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<ArticleDeskServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken) =>
        Respond(await articles.GetAsync(id, cancellationToken));

    /// <summary>
    /// Saves an article's head and its whole body, from the version the caller read. An article that is no longer a
    /// draft is <c>editorial.item.state.conflict</c>; one that changed underneath is
    /// <c>editorial.item.stale.conflict</c>. An omitted <c>slug</c> keeps the current one and an omitted
    /// <c>blocks</c> leaves the body exactly as it is, because an omission must not destroy what cannot be put back.
    /// </summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<ArticleDeskServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Save(
        Guid id, SaveArticleViewModel input, CancellationToken cancellationToken) =>
        Respond(await articles.SaveAsync(id, input, cancellationToken));

    private IActionResult Respond<T>(OperationResult<T> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
}

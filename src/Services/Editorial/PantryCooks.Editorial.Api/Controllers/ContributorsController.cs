using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Editorial.Domain.Facade;
using PantryCooks.Editorial.Domain.Managers.Contributors;

namespace PantryCooks.Editorial.Api.Controllers;

/// <summary>
/// A contributor's public page (<c>/api/v1/contributors/{slug}</c>, ED-09, RP.4.3): the name a reader sees, the
/// sentence under it, where they come from and their own site.
/// </summary>
/// <remarks>
/// <para>
/// Editorial's <b>first anonymous read</b>. It is what a byline links to, so it exists only while the desk has
/// published the page: a draft, one in review, one approved, one archived and an address nobody has taken all
/// answer the same 404 (<c>.claude/rules/tenancy.md</c>, "Resolution"), so the address cannot be used to learn that
/// somebody's profile is being written or was turned down.
/// </para>
/// <para>
/// Nothing personal is in the answer and nothing varies by visitor, which is what lets the public page that renders
/// it be identical for everybody (<c>.claude/rules/gateway.md</c>).
/// </para>
/// </remarks>
[ApiController]
[AllowAnonymous]
[Route("api/v1/contributors")]
public sealed class ContributorsController(IContributorPageFacade contributors) : ControllerBase
{
    /// <summary>The contributor whose published page is read at that address.</summary>
    [HttpGet("{slug}")]
    [ProducesResponseType<ContributorPageServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(string slug, CancellationToken cancellationToken)
    {
        var result = await contributors.ReadAsync(slug, cancellationToken);

        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }
}

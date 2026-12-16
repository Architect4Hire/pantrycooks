using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Community.Domain.Facade;
using PantryCooks.Community.Domain.Managers.Profiles;

namespace PantryCooks.Community.Api.Controllers;

/// <summary>
/// A cook's public profile (<c>/api/v1/profiles</c>, CM-08, RP.3.9): public content, read by anyone.
/// </summary>
/// <remarks>
/// <para>
/// Anonymous, because a profile page is. The SSR host reads this when it renders one, with a timeout of its own
/// (<c>.claude/rules/seo-ssr.md</c>, "Rendering").
/// </para>
/// <para>
/// <b>Only what the account chose to make public.</b> The name, the sentence and the picture are the reading a
/// moderator passed — never the author's latest, which may be waiting — and the three sections carry published
/// content only: recipes still public, reviews whose words were passed, check-ins the gallery shows. Nothing of the
/// account itself is here, and there is no field in the shape it answers that an email address, an account id, a
/// household or a diet could travel in.
/// </para>
/// <para>
/// A handle with no published profile behind it is a 404 and says nothing about why: nobody has taken it, nobody has
/// read it yet, a moderator refused it, and a deleted account all answer alike
/// (<c>.claude/rules/api-contract.md</c>, "Shapes").
/// </para>
/// </remarks>
[ApiController]
[AllowAnonymous]
[Route("api/v1/profiles")]
public sealed class ProfilesController(IPublicProfileFacade profiles) : ControllerBase
{
    /// <summary>
    /// One cook's profile: the name, the sentence, the picture, what it has to show in figures, and the first page
    /// of its recipes, its reviews and its check-ins.
    /// </summary>
    /// <remarks>
    /// Every section's first page is in this one answer, so the page renders on the server in one call; "Load more"
    /// reads that section's own route.
    /// </remarks>
    [HttpGet("{handle}")]
    [ProducesResponseType<PublicProfileServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Read(string handle, CancellationToken cancellationToken)
    {
        var result = await profiles.ReadAsync(handle, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }

    /// <summary>
    /// One page of a profile's published recipes, newest first. <c>cursor</c> is the <c>nextCursor</c> of the page
    /// before.
    /// </summary>
    [HttpGet("{handle}/recipes")]
    [ProducesResponseType<ProfileRecipesServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Recipes(
        string handle, [FromQuery] string? cursor, [FromQuery] int? limit, CancellationToken cancellationToken)
    {
        var result = await profiles.ReadRecipesAsync(handle, cursor, limit, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }

    /// <summary>One page of a profile's published reviews, most recently published first.</summary>
    [HttpGet("{handle}/reviews")]
    [ProducesResponseType<ProfileReviewsServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Reviews(
        string handle, [FromQuery] string? cursor, [FromQuery] int? limit, CancellationToken cancellationToken)
    {
        var result = await profiles.ReadReviewsAsync(handle, cursor, limit, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }

    /// <summary>One page of a profile's published "I made it" check-ins, most recently published first.</summary>
    [HttpGet("{handle}/made-its")]
    [ProducesResponseType<ProfileMadeItsServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> MadeIts(
        string handle, [FromQuery] string? cursor, [FromQuery] int? limit, CancellationToken cancellationToken)
    {
        var result = await profiles.ReadMadeItsAsync(handle, cursor, limit, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }
}

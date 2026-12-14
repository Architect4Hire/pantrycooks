using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Audit;

namespace PantryCooks.Recipes.Api.Controllers;

/// <summary>
/// Recipes' admin audit log (RP.3.1, AD-09): every action the editors and the test kitchen took on a recipe, every
/// confirmed parse, and every tag override set or cleared. <c>PlatformAdmin</c>'s to read, and nobody else's.
/// </summary>
/// <remarks>
/// The route sits under this service's existing admin prefix, so the gateway already sends it here. The page, the
/// filters and the shape are <c>AdminAuditControllerBase</c>'s, which every service answers the same way.
/// </remarks>
[Route("api/v1/admin/recipes/audit")]
public sealed class RecipesAuditController(IAdminAuditFacade audit) : AdminAuditControllerBase(audit);

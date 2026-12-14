using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Audit;

namespace PantryCooks.Community.Api.Controllers;

/// <summary>
/// Community's admin audit log (RP.3.1, AD-09): every moderation decision — what was approved, refused or sent back,
/// by which moderator, why and when. <c>PlatformAdmin</c>'s to read, and nobody else's: a moderator's own decisions
/// are not a moderator's to review (<c>.claude/rules/auth.md</c>, "Authorization").
/// </summary>
/// <remarks>
/// The page, the filters and the shape are <c>AdminAuditControllerBase</c>'s, which every service answers the same
/// way. The route sits under this service's own admin prefix, so the gateway already sends it here.
/// </remarks>
[Route("api/v1/admin/community/audit")]
public sealed class CommunityAuditController(IAdminAuditFacade audit) : AdminAuditControllerBase(audit);

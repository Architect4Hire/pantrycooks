using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Audit;

namespace PantryCooks.Editorial.Api.Controllers;

/// <summary>
/// Editorial's admin audit log (RP.3.1, AD-09): every move through the workflow — what was written, sent for review,
/// approved, sent back, scheduled, published or archived, by whom, in which role, why and when; and what the Worker
/// published on a schedule, recorded as the service. <c>PlatformAdmin</c>'s to read, and nobody else's: an editor's
/// own decisions are not an editor's to review (<c>.claude/rules/auth.md</c>, "Authorization").
/// </summary>
/// <remarks>
/// The page, the filters and the shape are <c>AdminAuditControllerBase</c>'s, which every service answers the same
/// way. The route sits under this service's own admin prefix, so the gateway already sends it here.
/// </remarks>
[Route("api/v1/admin/editorial/audit")]
public sealed class EditorialAuditController(IAdminAuditFacade audit) : AdminAuditControllerBase(audit);

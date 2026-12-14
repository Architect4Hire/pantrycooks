using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Audit;

namespace PantryCooks.Catalog.Api.Controllers;

/// <summary>
/// Catalog's admin audit log (RP.3.1, AD-09): every ingredient an editor created, saved, merged, retired or
/// reinstated — the record RP.0.9 left for this prompt (PC-62). <c>PlatformAdmin</c>'s to read, and nobody else's.
/// </summary>
/// <remarks>
/// The route sits under this service's existing admin prefix, so the gateway already sends it here. The page, the
/// filters and the shape are <c>AdminAuditControllerBase</c>'s, which every service answers the same way.
/// </remarks>
[Route("api/v1/admin/catalog/audit")]
public sealed class CatalogAuditController(IAdminAuditFacade audit) : AdminAuditControllerBase(audit);

using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Audit;

namespace PantryCooks.Commerce.Api.Controllers;

/// <summary>
/// Commerce's admin audit log (RP.3.1, AD-09): who added, changed, turned off or turned on each affiliate link, in which
/// role and when. <c>PlatformAdmin</c>'s to read, and nobody else's.
/// </summary>
[Route("api/v1/admin/commerce/audit")]
public sealed class CommerceAuditController(IAdminAuditFacade audit) : AdminAuditControllerBase(audit);

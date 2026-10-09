using Ayarla.Application.DTOs.Admin;
using Ayarla.Application.DTOs.Trust;
using Ayarla.Infrastructure.Services;
using Ayarla.WebAPI.Authentication;
using Ayarla.Application.Interfaces.Services;
using Ayarla.WebAPI.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ayarla.WebAPI.Controllers;

[Authorize(Policy = AuthorizationPolicies.PlatformAdmin)]
[ApiController]
[Route("api/platform-admin")]
public sealed class PlatformAdminController : ControllerBase
{
    private readonly IPlatformAdminService _adminService;

    public PlatformAdminController(IPlatformAdminService adminService)
    {
        _adminService = adminService;
    }

    [HttpGet("summary")]
    public async Task<ActionResult<PlatformSummaryDto>> GetSummary() =>
        Ok(await _adminService.GetSummaryAsync());

    [HttpGet("businesses")]
    public async Task<ActionResult<IReadOnlyList<PlatformBusinessDto>>> GetBusinesses() =>
        Ok(await _adminService.GetBusinessesAsync());

    [HttpGet("businesses/page")]
    public async Task<IActionResult> GetBusinessesPage(
        [FromQuery] Ayarla.Application.DTOs.Common.CursorPageRequestDto request,
        [FromQuery] string? search, CancellationToken cancellationToken)
        => Ok(await _adminService.GetBusinessesPageAsync(request, search, cancellationToken));

    [HttpPost("businesses/{id:guid}/decision")]
    public async Task<IActionResult> BusinessDecision(Guid id, BusinessDecisionDto request, [FromServices] BusinessTrustService service)
    { await service.DecideAsync(User.GetRequiredUserId(), id, request); return NoContent(); }
    [HttpGet("reports")]
    public async Task<IActionResult> Reports([FromServices] ModerationService service) => Ok(await service.ListAsync(User.GetRequiredUserId(), true));
    [HttpGet("reports/page")]
    public async Task<IActionResult> ReportsPage([FromServices] ModerationService service,
        [FromQuery] Ayarla.Application.DTOs.Common.CursorPageRequestDto request, CancellationToken cancellationToken)
        => Ok(await service.ListPageAsync(User.GetRequiredUserId(), true, request, cancellationToken));
    [HttpPost("reports/{id:guid}/decision")]
    public async Task<IActionResult> ReportDecision(Guid id, ModerationDecisionDto request, [FromServices] ModerationService service)
    { await service.DecideAsync(User.GetRequiredUserId(), id, request, false); return NoContent(); }
    [HttpPost("reports/{id:guid}/appeal-decision")]
    public async Task<IActionResult> AppealDecision(Guid id, ModerationDecisionDto request, [FromServices] ModerationService service)
    { await service.DecideAsync(User.GetRequiredUserId(), id, request, true); return NoContent(); }
}

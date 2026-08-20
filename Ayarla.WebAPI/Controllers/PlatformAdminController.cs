using Ayarla.Application.DTOs.Admin;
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
}

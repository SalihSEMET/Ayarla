using Ayarla.Application.DTOs.Dashboard;
using Ayarla.Application.Interfaces.Services;
using Ayarla.WebAPI.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ayarla.WebAPI.Controllers;

[Authorize(Policy = AuthorizationPolicies.BusinessOwner)]
[ApiController]
[Route("api/[controller]")]
public class DashboardController : ControllerBase
{
    private readonly IDashboardManager _dashboardManager;

    public DashboardController(IDashboardManager dashboardManager)
    {
        _dashboardManager = dashboardManager;
    }

    [HttpGet("appointments")]
    public async Task<IActionResult> GetAppointments()
    {
        var appointments = await _dashboardManager.GetAppointmentsAsync();
        return Ok(appointments);
    }

    [HttpGet("appointments/page")]
    public async Task<IActionResult> GetAppointmentsPage(
        [FromQuery] Ayarla.Application.DTOs.Common.CursorPageRequestDto request, CancellationToken cancellationToken)
        => Ok(await _dashboardManager.GetAppointmentsPageAsync(request, cancellationToken));
}

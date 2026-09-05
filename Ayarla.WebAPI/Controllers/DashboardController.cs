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

    [HttpPut("appointments/{appointmentId}/status")]
    public async Task<IActionResult> UpdateStatus(Guid appointmentId, [FromBody] UpdateAppointmentStatusDto request)
    {
        await _dashboardManager.UpdateAppointmentStatusAsync(appointmentId, request.NewStatus);
        return Ok(new { message = "Appointment status successfully updated." });
    }
}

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
        try
        {
            var appointments = await _dashboardManager.GetAppointmentsAsync();
            return Ok(appointments);
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPut("appointments/{appointmentId}/status")]
    public async Task<IActionResult> UpdateStatus(Guid appointmentId, [FromBody] UpdateAppointmentStatusDto request)
    {
        try
        {
            var success = await _dashboardManager.UpdateAppointmentStatusAsync(appointmentId, request.NewStatus);
            if (success)
            {
                return Ok(new { message = "Appointment status successfully updated." });
            }
            return BadRequest(new { message = "The appointment could not be found or updated." });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}

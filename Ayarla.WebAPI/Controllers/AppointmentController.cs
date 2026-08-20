using System.IdentityModel.Tokens.Jwt;
using Ayarla.Application.DTOs.Appointment;
using Ayarla.Application.Interfaces.Services;
using Ayarla.WebAPI.Authorization;
using Ayarla.WebAPI.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Claims;

namespace Ayarla.WebAPI.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AppointmentController : ControllerBase
{
    private readonly IAppointmentManager _appointmentManager;
    public AppointmentController(IAppointmentManager appointmentManager)
    {
        _appointmentManager = appointmentManager;
    }
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Discovery)]
    [HttpGet("available-slots")]
    public async Task<IActionResult> GetAvailableSlots(
        [FromQuery] Guid businessId,
        [FromQuery] Guid employeeId,
        [FromQuery] Guid serviceId,
        [FromQuery] DateOnly date)
    {
        try
        {
            var slots = await _appointmentManager.GetAvailableTimeSlotsAsync(
                businessId,
                employeeId,
                serviceId,
                date);
            return Ok(slots);
        }
        catch (Exception ex)
        {
            return BadRequest(new {message = ex.Message});
        }
    }
    [Authorize(Policy = AuthorizationPolicies.Customer)]
    [HttpGet("mine")]
    public async Task<ActionResult<IReadOnlyList<CustomerAppointmentDto>>> GetMine() =>
        Ok(await _appointmentManager.GetCustomerAppointmentsAsync(User.GetRequiredUserId()));

    [Authorize(Policy = AuthorizationPolicies.Customer)]
    [HttpPut("{appointmentId:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid appointmentId)
    {
        await _appointmentManager.CancelCustomerAppointmentAsync(
            User.GetRequiredUserId(),
            appointmentId);
        return NoContent();
    }

    [Authorize(Policy = AuthorizationPolicies.Customer)]
    [HttpPost("book")]
    public async Task<IActionResult> BookAppointment([FromBody] CreateAppointmentDto request)
    {
        try
        {
            var customerIdClaim = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
            if(string.IsNullOrEmpty(customerIdClaim)) return Unauthorized("User ID Not Found");
            var customerId = Guid.Parse(customerIdClaim);
            var appointmentId = await _appointmentManager.CreateAppointmentAsync(customerId , request);
            return Ok(new {message = "Your appointment has been successfully created and is awaiting confirmation.", appointmentId});
        }
        catch(Exception ex)
        {
            return BadRequest(new {message = ex.Message});
        }
    }
}

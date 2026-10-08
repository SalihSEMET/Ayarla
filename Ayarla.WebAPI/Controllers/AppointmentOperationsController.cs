using Ayarla.Application.DTOs.Appointment;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Enums;
using Ayarla.WebAPI.Authentication;
using Ayarla.WebAPI.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ayarla.WebAPI.Controllers;

[ApiController, Route("api/appointment-operations")]
[Authorize(Policy = AuthorizationPolicies.AppointmentStaff)]
public sealed class AppointmentOperationsController(IAppointmentOperationsManager operations) : ControllerBase
{
    [HttpGet("calendar")]
    public async Task<IActionResult> Calendar(DateOnly from, DateOnly to, Guid? employeeId, AppointmentStatus? status, CancellationToken ct) =>
        Ok(await operations.GetCalendarAsync(User.GetRequiredUserId(), from, to, employeeId, status, ct));
    [HttpPost("walk-in")]
    public async Task<IActionResult> WalkIn(WalkInAppointmentDto request, CancellationToken ct) =>
        Ok(new { appointmentId = await operations.CreateWalkInAsync(User.GetRequiredUserId(), request, ct) });
    [HttpPut("{id:guid}/reschedule")]
    public async Task<IActionResult> Reschedule(Guid id, RescheduleAppointmentDto request, CancellationToken ct)
    { await operations.RescheduleAsync(User.GetRequiredUserId(), id, false, request, ct); return NoContent(); }
    [HttpGet("{id:guid}/reschedule-slots")]
    public async Task<IActionResult> Slots(Guid id, DateOnly date, CancellationToken ct) =>
        Ok(await operations.GetRescheduleSlotsAsync(User.GetRequiredUserId(), id, false, date, ct));
    [HttpGet("{id:guid}/calendar-file")]
    public async Task<IActionResult> Export(Guid id, CancellationToken ct) =>
        Ok(await operations.ExportCalendarAsync(User.GetRequiredUserId(), id, false, ct));
}

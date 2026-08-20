using Ayarla.Application.DTOs.Attendance;
using Ayarla.Application.Interfaces.Services;
using Ayarla.WebAPI.Authentication;
using Ayarla.WebAPI.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ayarla.WebAPI.Controllers;

[ApiController]
[Route("api/attendance")]
public sealed class AttendanceController : ControllerBase
{
    private readonly IAttendanceManager _attendanceManager;

    public AttendanceController(IAttendanceManager attendanceManager)
    {
        _attendanceManager = attendanceManager;
    }

    [Authorize(Policy = AuthorizationPolicies.BusinessOwner)]
    [HttpGet("qr")]
    public async Task<ActionResult<AttendanceQrCodeDto>> GetQrCode() =>
        Ok(await _attendanceManager.GetCurrentQrCodeAsync());

    [Authorize(Policy = AuthorizationPolicies.Employee)]
    [HttpPost("scan")]
    public async Task<ActionResult<AttendanceScanResultDto>> Scan(
        [FromBody] ScanAttendanceDto request) =>
        Ok(await _attendanceManager.ScanAsync(User.GetRequiredUserId(), request.Token));

    [Authorize(Policy = AuthorizationPolicies.Employee)]
    [HttpGet("me/shifts")]
    public async Task<ActionResult<IReadOnlyList<AttendanceShiftDto>>> GetMyShifts(
        [FromQuery] DateOnly? date) =>
        Ok(await _attendanceManager.GetMyShiftsAsync(User.GetRequiredUserId(), date));

    [Authorize(Policy = AuthorizationPolicies.BusinessOwner)]
    [HttpGet("shifts")]
    public async Task<ActionResult<IReadOnlyList<AttendanceShiftDto>>> GetTenantShifts(
        [FromQuery] DateOnly? date) =>
        Ok(await _attendanceManager.GetTenantShiftsAsync(date));
}

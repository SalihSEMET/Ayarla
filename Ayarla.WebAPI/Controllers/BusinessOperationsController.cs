using Ayarla.Application.DTOs.Business;
using Ayarla.Application.Interfaces.Services;
using Ayarla.WebAPI.Authentication;
using Ayarla.WebAPI.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ayarla.WebAPI.Controllers;

[ApiController, Route("api/business-operations")]
[Authorize(Policy = AuthorizationPolicies.AppointmentStaff)]
public sealed class BusinessOperationsController(IBusinessOperationsManager operations) : ControllerBase
{
    private Guid Actor => User.GetRequiredUserId();
    [HttpGet("access")]
    public async Task<IActionResult> Access(CancellationToken ct) => Ok(await operations.GetAccessAsync(Actor, ct));
    [HttpGet("employees")]
    public async Task<IActionResult> Employees(CancellationToken ct) => Ok(await operations.GetEmployeesAsync(Actor, ct));
    [HttpGet("services/{employeeId:guid}")]
    public async Task<IActionResult> Services(Guid employeeId, CancellationToken ct) => Ok(await operations.GetServicesAsync(Actor, employeeId, ct));
    [HttpGet("schedules/{employeeId:guid}")]
    public async Task<IActionResult> Schedules(Guid employeeId, DateOnly from, DateOnly to, CancellationToken ct) => Ok(await operations.GetSchedulesAsync(Actor, employeeId, from, to, ct));
    [HttpGet("finance")]
    public async Task<IActionResult> Finance(DateOnly from, DateOnly to, CancellationToken ct) => Ok(await operations.GetFinanceAsync(Actor, from, to, ct));
    [HttpGet("templates/{employeeId:guid}")]
    public async Task<IActionResult> Templates(Guid employeeId, CancellationToken ct) => Ok(await operations.GetTemplatesAsync(Actor, employeeId, ct));
    [HttpPost("templates")]
    public async Task<IActionResult> SaveTemplate(SaveScheduleTemplateDto request, CancellationToken ct) => Ok(new { id = await operations.SaveTemplateAsync(Actor, request, ct) });
    [HttpPost("templates/apply")]
    public async Task<IActionResult> Apply(ApplyScheduleTemplateDto request, CancellationToken ct) => Ok(new { count = await operations.ApplyTemplateAsync(Actor, request, ct) });
    [HttpPost("schedules/copy-week")]
    public async Task<IActionResult> Copy(CopyScheduleWeekDto request, CancellationToken ct) => Ok(new { count = await operations.CopyWeekAsync(Actor, request, ct) });
    [HttpPut("schedules/bulk")]
    public async Task<IActionResult> Bulk(BulkScheduleDto request, CancellationToken ct) => Ok(new { count = await operations.ReplaceSchedulesAsync(Actor, request, ct) });
    [HttpGet("exceptions")]
    public async Task<IActionResult> Exceptions(DateTimeOffset start, DateTimeOffset end, CancellationToken ct) => Ok(await operations.GetExceptionsAsync(Actor, start, end, ct));
    [HttpPost("exceptions")]
    public async Task<IActionResult> AddException(CreateAvailabilityExceptionDto request, CancellationToken ct) => Ok(new { id = await operations.AddExceptionAsync(Actor, request, ct) });
    [HttpDelete("exceptions/{id:guid}")]
    public async Task<IActionResult> RemoveException(Guid id, CancellationToken ct) { await operations.RemoveExceptionAsync(Actor, id, ct); return NoContent(); }
    [HttpGet("permissions")]
    public async Task<IActionResult> Permissions(CancellationToken ct) => Ok(await operations.GetPermissionsAsync(Actor, ct));
    [HttpPut("permissions/{employeeId:guid}")]
    public async Task<IActionResult> SetPermissions(Guid employeeId, UpdateStaffPermissionDto request, CancellationToken ct)
    { await operations.SetPermissionsAsync(Actor, employeeId, request, ct); return NoContent(); }
}

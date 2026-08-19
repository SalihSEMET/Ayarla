using Ayarla.Application.DTOs.EmployeeSchedule;
using Ayarla.Application.Interfaces.Services;
using Ayarla.WebAPI.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ayarla.WebAPI.Controllers;

[Authorize(Policy = AuthorizationPolicies.BusinessOwner)]
[ApiController]
[Route("api/employee-schedules")]
public class EmployeeScheduleController : ControllerBase
{
    private readonly IEmployeeScheduleManager _scheduleManager;

    public EmployeeScheduleController(IEmployeeScheduleManager scheduleManager)
    {
        _scheduleManager = scheduleManager;
    }

    [HttpPost]
    public async Task<IActionResult> AddSchedule([FromBody] CreateEmployeeScheduleDto request)
    {
        try
        {
            var id = await _scheduleManager.AddScheduleAsync(request);
            return Ok(new { message = "Employee schedule added.", scheduleId = id });
        }
        catch (Exception exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpGet("employee/{employeeId:guid}")]
    public async Task<IActionResult> GetSchedulesByEmployee(Guid employeeId)
    {
        try
        {
            return Ok(await _scheduleManager.GetSchedulesByEmployeeIdAsync(employeeId));
        }
        catch (Exception exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> UpdateSchedule(
        Guid id,
        [FromBody] CreateEmployeeScheduleDto request)
    {
        try
        {
            await _scheduleManager.UpdateScheduleAsync(id, request);
            return Ok(new { message = "Employee schedule updated." });
        }
        catch (Exception exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> DeleteSchedule(Guid id)
    {
        try
        {
            await _scheduleManager.DeleteScheduleAsync(id);
            return Ok(new { message = "Employee schedule deleted." });
        }
        catch (Exception exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }
}

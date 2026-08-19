using Ayarla.Application.DTOs.EmployeeShift;
using Ayarla.Application.Interfaces.Services;
using Ayarla.WebAPI.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ayarla.WebAPI.Controllers;

[Authorize(Policy = AuthorizationPolicies.BusinessOwner)]
[ApiController]
[Route("api/[controller]")]
public class EmployeeShiftController : ControllerBase
{
    private readonly IEmployeeShiftManager _shiftManager;
    public EmployeeShiftController(IEmployeeShiftManager shiftManager)
    {
        _shiftManager = shiftManager;
    }
    [HttpPost]
    public async Task<IActionResult> AddShift([FromBody] CreateEmployeeShiftDto request)
    {
        try
        {
            var id = await _shiftManager.AddShiftAsync(request);
            return Ok(new{message = "Shift Successfully Added", shiftId = id});
        }
        catch(Exception ex)
        {
            return BadRequest(new{message = ex.Message});
        }
    }
    [HttpGet("employee/{employeeId}")]
    public async Task<IActionResult> GetShiftsByEmployee(Guid employeeId)
    {
        try
        {
            var shifts = await _shiftManager.GetShiftsByEmployeeIdAsync(employeeId);
            return Ok(shifts);
        }
        catch(Exception ex)
        {
            return BadRequest(new{message = ex.Message});
        }
    }
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateShift(Guid id,[FromBody] CreateEmployeeShiftDto request)
    {
        try
        {
            await _shiftManager.UpdateShiftAsync(id,request);
            return Ok(new{message = "Shift Successfully Updated"});
        }
        catch(Exception ex)
        {
            return BadRequest(new{message = ex.Message});
        }
    }
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteShift(Guid id)
    {
        try
        {
            await _shiftManager.DeleteShiftAsync(id);
            return Ok(new{message = "Shift Successfully Deleted."});
        }
        catch(Exception ex)
        {
            return BadRequest(new{message = ex.Message});
        }
    }
}

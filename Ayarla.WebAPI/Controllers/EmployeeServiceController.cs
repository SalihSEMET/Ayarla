using Ayarla.Application.DTOs.EmployeeService;
using Ayarla.Application.Interfaces.Services;
using Ayarla.WebAPI.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ayarla.WebAPI.Controllers;

[Authorize(Policy = AuthorizationPolicies.BusinessOwner)]
[ApiController]
[Route("api/[controller]")]
public class EmployeeServiceController : ControllerBase
{
    private readonly IEmployeeServiceManager _serviceManager;
    public EmployeeServiceController(IEmployeeServiceManager serviceManaeger)
    {
        _serviceManager = serviceManaeger;
    }
    [HttpPost]
    public async Task<IActionResult> AddService([FromBody] CreateEmployeeServiceDto request)
    {
        try
        {
            var id = await _serviceManager.AddServiceAsync(request);
            return Ok(new {message = "Service Added Successfully", serviceId = id});
        }
        catch(Exception ex)
        {
            return BadRequest(new {message = ex.Message});
        }
    }
    [HttpGet("employee/{employeeId}")]
    public async Task<IActionResult> GetServicesByEmployee(Guid employeeId)
    {
        try
        {
            var services = await _serviceManager.GetServicesByEmployeeIdAsync(employeeId);
            return Ok(services);
        }
        catch(Exception ex)
        {
            return BadRequest(new{message = ex.Message});
        }
    }
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateService(Guid id,[FromBody] CreateEmployeeServiceDto request)
    {
        try
        {
            await _serviceManager.UpdateServiceAsync(id,request);
            return Ok("Service updated successfully.");
        }
        catch(Exception ex)
        {
            return BadRequest(new{message = ex.Message});
        }
    }
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteService(Guid id)
    {
        try
        {
            await _serviceManager.DeleteServiceAsync(id);
            return Ok(new{message = "Service Successfully Deleted."});
        }
        catch(Exception ex)
        {
            return BadRequest(new{message = ex.Message});
        }
    }
}

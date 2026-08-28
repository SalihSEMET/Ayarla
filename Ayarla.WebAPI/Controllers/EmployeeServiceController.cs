using Ayarla.Application.DTOs.EmployeeService;
using Ayarla.Application.Interfaces.Services;
using Ayarla.WebAPI.Authentication;
using Ayarla.WebAPI.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ayarla.WebAPI.Controllers;

[ApiController]
[Route("api/[controller]")]
public class EmployeeServiceController : ControllerBase
{
    private readonly IEmployeeServiceManager _serviceManager;
    public EmployeeServiceController(IEmployeeServiceManager serviceManaeger)
    {
        _serviceManager = serviceManaeger;
    }
    [Authorize(Policy = AuthorizationPolicies.BusinessOwner)]
    [HttpPost]
    public async Task<IActionResult> AddService([FromBody] CreateEmployeeServiceDto request)
    {
        var id = await _serviceManager.AddServiceAsync(request);
        return Ok(new {message = "Service Added Successfully", serviceId = id});
    }

    [Authorize(Policy = AuthorizationPolicies.Employee)]
    [HttpPost("proposals")]
    public async Task<IActionResult> ProposeService([FromBody] ProposeEmployeeServiceDto request)
    {
        var id = await _serviceManager.ProposeServiceAsync(User.GetRequiredUserId(), request);
        return Ok(new { message = "Service proposal submitted for approval.", serviceId = id });
    }

    [Authorize(Policy = AuthorizationPolicies.BusinessOwner)]
    [HttpGet("employee/{employeeId}")]
    public async Task<IActionResult> GetServicesByEmployee(Guid employeeId)
    {
        var services = await _serviceManager.GetServicesByEmployeeIdAsync(employeeId);
        return Ok(services);
    }

    [Authorize(Policy = AuthorizationPolicies.BusinessOwner)]
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateService(Guid id,[FromBody] CreateEmployeeServiceDto request)
    {
        await _serviceManager.UpdateServiceAsync(id,request);
        return Ok("Service updated successfully.");
    }

    [Authorize(Policy = AuthorizationPolicies.BusinessOwner)]
    [HttpPut("{id}/approval")]
    public async Task<IActionResult> ApproveService(
        Guid id,
        [FromBody] ApproveEmployeeServiceDto request)
    {
        await _serviceManager.ApproveServiceAsync(id, request);
        return Ok(new { message = "Service proposal approved." });
    }

    [Authorize(Policy = AuthorizationPolicies.BusinessOwner)]
    [HttpPut("{id}/rejection")]
    public async Task<IActionResult> RejectService(
        Guid id,
        [FromBody] RejectEmployeeServiceDto request)
    {
        await _serviceManager.RejectServiceAsync(id, request);
        return Ok(new { message = "Service proposal rejected." });
    }

    [Authorize(Policy = AuthorizationPolicies.BusinessOwner)]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteService(Guid id)
    {
        await _serviceManager.DeleteServiceAsync(id);
        return Ok(new{message = "Service Successfully Deleted."});
    }
}

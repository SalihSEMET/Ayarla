using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Ayarla.Application.DTOs.EmployeeService;
using Ayarla.Application.Interfaces.Services;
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

    [Authorize(Policy = AuthorizationPolicies.Employee)]
    [HttpPost("proposals")]
    public async Task<IActionResult> ProposeService([FromBody] ProposeEmployeeServiceDto request)
    {
        var subject = User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        if (!Guid.TryParse(subject, out var userId))
        {
            return Unauthorized(new { message = "User ID claim is missing." });
        }

        try
        {
            var id = await _serviceManager.ProposeServiceAsync(userId, request);
            return Ok(new { message = "Service proposal submitted for approval.", serviceId = id });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [Authorize(Policy = AuthorizationPolicies.BusinessOwner)]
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

    [Authorize(Policy = AuthorizationPolicies.BusinessOwner)]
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

    [Authorize(Policy = AuthorizationPolicies.BusinessOwner)]
    [HttpPut("{id}/approval")]
    public async Task<IActionResult> ApproveService(
        Guid id,
        [FromBody] ApproveEmployeeServiceDto request)
    {
        try
        {
            await _serviceManager.ApproveServiceAsync(id, request);
            return Ok(new { message = "Service proposal approved." });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [Authorize(Policy = AuthorizationPolicies.BusinessOwner)]
    [HttpPut("{id}/rejection")]
    public async Task<IActionResult> RejectService(
        Guid id,
        [FromBody] RejectEmployeeServiceDto request)
    {
        try
        {
            await _serviceManager.RejectServiceAsync(id, request);
            return Ok(new { message = "Service proposal rejected." });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [Authorize(Policy = AuthorizationPolicies.BusinessOwner)]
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

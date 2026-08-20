using Ayarla.Application.DTOs.Discovery;
using Ayarla.Application.Interfaces.Services;
using Ayarla.WebAPI.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Ayarla.WebAPI.Controllers;

[AllowAnonymous]
[ApiController]
[Route("api/[controller]")]
[EnableRateLimiting(RateLimitPolicies.Discovery)]
public class DiscoveryController : ControllerBase
{
    private readonly IDiscoveryManager _discoveryManager;

    public DiscoveryController(IDiscoveryManager discoveryManager)
    {
        _discoveryManager = discoveryManager;
    }

    [HttpGet("businesses")]
    public async Task<IActionResult> GetBusinesses([FromQuery] BusinessSearchRequestDto request)
    {
        try
        {
            return Ok(await _discoveryManager.SearchBusinessesAsync(request));
        }
        catch (Exception exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpGet("business/{tenantId:guid}/employees")]
    public async Task<IActionResult> GetBusinessEmployees(Guid tenantId)
    {
        try
        {
            return Ok(await _discoveryManager.GetEmployeesByTenantAsync(tenantId));
        }
        catch (Exception exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpGet("business/{tenantId:guid}/services")]
    public async Task<IActionResult> GetBusinessServices(Guid tenantId)
    {
        try
        {
            return Ok(await _discoveryManager.GetServicesByTenantAsync(tenantId));
        }
        catch (Exception exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }
}

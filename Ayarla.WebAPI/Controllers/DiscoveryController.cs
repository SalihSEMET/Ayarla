using Ayarla.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ayarla.WebAPI.Controllers;

[AllowAnonymous]
[ApiController]
[Route("api/[controller]")]
public class DiscoveryController : ControllerBase
{
    private readonly IDiscoveryManager _discoveryManager;
    public DiscoveryController(IDiscoveryManager discoveryManager)
    {
        _discoveryManager = discoveryManager;
    }
    [HttpGet("businesses")]
    public async Task<IActionResult> GetBusinesses([FromQuery] string? city)
    {
        try
        {
            var businesses = await _discoveryManager.GetAllBusinessesAsync(city);
            return Ok(businesses);
        }
        catch (Exception ex)
        {
            return BadRequest(new {message = ex.Message});
        }
    }
    [HttpGet("business/{tenantId}/employees")]
    public async Task<IActionResult> GetBusinessEmployees(Guid tenantId)
    {
        try
        {
            var employees = await _discoveryManager.GetEmployeesByTenantAsync(tenantId);
            return Ok(employees);
        }
        catch ( Exception ex)
        {
            return BadRequest(new {message = ex.Message});
        }
    }
    [HttpGet("business/{tenantId}/services")]
    public async Task<IActionResult> GetBusinessServices(Guid tenantId)
    {
        try
        {
            var services = await _discoveryManager.GetServicesByTenantAsync(tenantId);
            return Ok(services);
        }
        catch ( Exception ex)
        {
            return BadRequest(new {message = ex.Message});
        }
    }
}
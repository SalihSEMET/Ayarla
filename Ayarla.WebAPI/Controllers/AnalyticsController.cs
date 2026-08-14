using Ayarla.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ayarla.WebAPI.Controllers;

[Authorize]
[ApiController]
[Route("api/[controller]")]
public class AnalyticsController : ControllerBase
{
    private readonly IAnalyticsManager _analyticsManager;

    public AnalyticsController(IAnalyticsManager analyticsManager)
    {
        _analyticsManager = analyticsManager;
    }

    [HttpGet("stats/{tenantId}")]
    public async Task<IActionResult> GetGeneralStats(Guid tenantId, [FromQuery] DateTime startDate, [FromQuery] DateTime endDate)
    {
        try
        {
            var stats = await _analyticsManager.GetGeneralStatsAsync(tenantId, startDate, endDate);
            return Ok(stats);
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("performance/{tenantId}")]
    public async Task<IActionResult> GetEmployeePerformance(Guid tenantId, [FromQuery] DateTime startDate, [FromQuery] DateTime endDate)
    {
        try
        {
            var performance = await _analyticsManager.GetEmployeePerformancesAsync(tenantId, startDate, endDate);
            return Ok(performance);
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}
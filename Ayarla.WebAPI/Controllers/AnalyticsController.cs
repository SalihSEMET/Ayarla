using Ayarla.Application.Interfaces.Services;
using Ayarla.WebAPI.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ayarla.WebAPI.Controllers;

[Authorize(Policy = AuthorizationPolicies.BusinessOwner)]
[ApiController]
[Route("api/[controller]")]
public class AnalyticsController : ControllerBase
{
    private readonly IAnalyticsManager _analyticsManager;

    public AnalyticsController(IAnalyticsManager analyticsManager)
    {
        _analyticsManager = analyticsManager;
    }

    [HttpGet("stats")]
    public async Task<IActionResult> GetGeneralStats([FromQuery] DateTime startDate, [FromQuery] DateTime endDate)
    {
        try
        {
            var stats = await _analyticsManager.GetGeneralStatsAsync(startDate, endDate);
            return Ok(stats);
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("performance")]
    public async Task<IActionResult> GetEmployeePerformance([FromQuery] DateTime startDate, [FromQuery] DateTime endDate)
    {
        try
        {
            var performance = await _analyticsManager.GetEmployeePerformancesAsync(startDate, endDate);
            return Ok(performance);
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}

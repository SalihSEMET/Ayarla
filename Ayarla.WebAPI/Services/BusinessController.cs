using Ayarla.Application.DTOs.Business;
using Ayarla.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Ayarla.WebAPI.Authorization;

namespace Ayarla.WebAPI.Controllers;

[AllowAnonymous]
[ApiController]
[Route("api/[controller]")]
[EnableRateLimiting(RateLimitPolicies.Identity)]
public class BusinessController : ControllerBase
{
    private readonly IBusinessService _businessService;
    public BusinessController(IBusinessService businessService)
    {
        _businessService = businessService;
    }
    [HttpPost("register")]
    public async Task<IActionResult> RegisterBusiness([FromBody] RegisterBusinessDto request)
    {
        try
        {
            var result = await _businessService.RegisterBusinessAsync(request);
            return Ok(result);
        }
        catch(Exception ex)
        {
            return BadRequest(new {message = ex.Message});
        }
    }
}

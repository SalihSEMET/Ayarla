using Ayarla.Application.DTOs.Business;
using Ayarla.Application.Interfaces.Services;
using Ayarla.WebAPI.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ayarla.WebAPI.Controllers;

[Authorize(Policy = AuthorizationPolicies.BusinessOwner)]
[ApiController]
[Route("api/business")]
public sealed class BusinessProfileController : ControllerBase
{
    private readonly IBusinessProfileManager _profileManager;

    public BusinessProfileController(IBusinessProfileManager profileManager)
    {
        _profileManager = profileManager;
    }

    [HttpGet("profile")]
    public async Task<ActionResult<BusinessProfileDto>> GetProfile() =>
        Ok(await _profileManager.GetProfileAsync());

    [HttpPut("opening-hours")]
    public async Task<IActionResult> ReplaceOpeningHours(
        [FromBody] UpdateBusinessOpeningHoursDto request)
    {
        try
        {
            await _profileManager.ReplaceOpeningHoursAsync(request);
            return NoContent();
        }
        catch (Exception exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }
}

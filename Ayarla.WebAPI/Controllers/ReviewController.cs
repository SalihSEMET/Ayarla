using System.IdentityModel.Tokens.Jwt;
using Ayarla.Application.DTOs.Review;
using Ayarla.Application.Interfaces.Services;
using Ayarla.WebAPI.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using Microsoft.AspNetCore.RateLimiting;

namespace Ayarla.WebAPI.Controllers;

[Authorize(Policy = AuthorizationPolicies.Customer)]
[ApiController]
[Route("api/[controller]")]
public class ReviewController : ControllerBase
{
    private readonly IReviewManager _reviewManager;

    public ReviewController(IReviewManager reviewManager)
    {
        _reviewManager = reviewManager;
    }

    [HttpPost]
    public async Task<IActionResult> CreateReview([FromBody] CreateReviewDto request)
    {
        try
        {
            var customerIdClaim = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
            if (string.IsNullOrEmpty(customerIdClaim)) return Unauthorized("User ID not found.");
            
            var customerId = Guid.Parse(customerIdClaim);

            await _reviewManager.CreateReviewAsync(customerId, request);
            return Ok(new { message = "Your review has been successfully recorded, thank you!" });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
    [HttpGet("business/{businessId:guid}")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Discovery)]
    public async Task<IActionResult> GetReviews(Guid businessId)
    {
        return Ok(await _reviewManager.GetBusinessReviewsAsync(businessId));
    }
}

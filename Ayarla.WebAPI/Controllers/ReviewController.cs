using Ayarla.Application.DTOs.Review;
using Ayarla.Application.Interfaces.Services;
using Ayarla.WebAPI.Authorization;
using Ayarla.WebAPI.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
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
        await _reviewManager.CreateReviewAsync(User.GetRequiredUserId(), request);
        return Ok(new { message = "Your review has been successfully recorded, thank you!" });
    }
    [HttpGet("business/{businessId:guid}")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Discovery)]
    public async Task<IActionResult> GetReviews(Guid businessId)
    {
        return Ok(await _reviewManager.GetBusinessReviewsAsync(businessId));
    }

    [HttpGet("business/{businessId:guid}/page")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Discovery)]
    public async Task<IActionResult> GetReviewsPage(Guid businessId,
        [FromQuery] Ayarla.Application.DTOs.Common.CursorPageRequestDto request, CancellationToken cancellationToken)
        => Ok(await _reviewManager.GetBusinessReviewsPageAsync(businessId, request, cancellationToken));
}

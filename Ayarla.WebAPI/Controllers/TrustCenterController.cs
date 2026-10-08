using Ayarla.Application.DTOs.Trust;
using Ayarla.Infrastructure.Services;
using Ayarla.WebAPI.Authentication;
using Ayarla.WebAPI.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Ayarla.WebAPI.Controllers;

[ApiController, Authorize, Route("api/trust-center")]
[EnableRateLimiting(RateLimitPolicies.Identity)]
public sealed class TrustCenterController(ModerationService moderation, BusinessTrustService businesses) : ControllerBase
{
    [HttpGet("reports")] public async Task<IActionResult> Reports() => Ok(await moderation.ListAsync(User.GetRequiredUserId(), false));
    [HttpGet("reports/page")]
    public async Task<IActionResult> ReportsPage(
        [FromQuery] Ayarla.Application.DTOs.Common.CursorPageRequestDto request, CancellationToken cancellationToken)
        => Ok(await moderation.ListPageAsync(User.GetRequiredUserId(), false, request, cancellationToken));
    [HttpPost("reports")] public async Task<IActionResult> Report(CreateReportDto request) => Ok(new { reportId = await moderation.ReportAsync(User.GetRequiredUserId(), request) });
    [HttpPost("reports/{id:guid}/appeal")] public async Task<IActionResult> Appeal(Guid id, TrustReasonDto request)
    { await moderation.AppealAsync(User.GetRequiredUserId(), id, request.Reason); return NoContent(); }
    [HttpGet("blocks")] public async Task<IActionResult> Blocks() => Ok(await moderation.GetBlocksAsync(User.GetRequiredUserId()));
    [HttpPost("blocks/{id:guid}")] public async Task<IActionResult> Block(Guid id, TrustReasonDto request)
    { await moderation.BlockAsync(User.GetRequiredUserId(), id, request.Reason, true); return NoContent(); }
    [HttpPost("blocks/{id:guid}/remove")] public async Task<IActionResult> Unblock(Guid id, TrustReasonDto request)
    { await moderation.BlockAsync(User.GetRequiredUserId(), id, request.Reason, false); return NoContent(); }
    [HttpGet("business"), Authorize(Policy = AuthorizationPolicies.BusinessOwner)]
    public async Task<IActionResult> OwnBusiness() => Ok(await businesses.GetOwnAsync(User.GetRequiredUserId()));
    [HttpPost("business/appeal"), Authorize(Policy = AuthorizationPolicies.BusinessOwner)]
    public async Task<IActionResult> BusinessAppeal(TrustReasonDto request)
    { await businesses.SubmitAppealAsync(User.GetRequiredUserId(), request.Reason); return NoContent(); }
}

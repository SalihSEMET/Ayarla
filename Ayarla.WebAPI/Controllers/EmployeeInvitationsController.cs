using Ayarla.Application.DTOs.Employee;
using Ayarla.Application.DTOs.Trust;
using Ayarla.Infrastructure.Services;
using Ayarla.WebAPI.Authentication;
using Ayarla.WebAPI.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Ayarla.WebAPI.Controllers;

[ApiController, Authorize, Route("api/employee-invitations")]
[EnableRateLimiting(RateLimitPolicies.Identity)]
public sealed class EmployeeInvitationsController(EmployeeInvitationService service) : ControllerBase
{
    [HttpGet] public async Task<IActionResult> Inbox([FromQuery] string? token) => Ok(await service.ListAsync(User.GetRequiredUserId(), false, token));
    [HttpGet("owner"), Authorize(Policy = AuthorizationPolicies.BusinessOwner)]
    public async Task<IActionResult> OwnerList() => Ok(await service.ListAsync(User.GetRequiredUserId(), true));
    [HttpPost, Authorize(Policy = AuthorizationPolicies.BusinessOwner)]
    public async Task<IActionResult> Create(CreateEmployeeDto request) => Ok(new { invitationId = await service.CreateAsync(User.GetRequiredUserId(), request) });
    [HttpPost("{id:guid}/decision")]
    public async Task<IActionResult> Decide(Guid id, InvitationDecisionDto request)
    { await service.DecideAsync(User.GetRequiredUserId(), id, request); return NoContent(); }
    [HttpPost("{id:guid}/cancel"), Authorize(Policy = AuthorizationPolicies.BusinessOwner)]
    public async Task<IActionResult> Cancel(Guid id, TrustReasonDto request)
    { await service.ManageAsync(User.GetRequiredUserId(), id, request.Reason, false); return NoContent(); }
    [HttpPost("{id:guid}/renew"), Authorize(Policy = AuthorizationPolicies.BusinessOwner)]
    public async Task<IActionResult> Renew(Guid id, TrustReasonDto request)
    { await service.ManageAsync(User.GetRequiredUserId(), id, request.Reason, true); return NoContent(); }
}

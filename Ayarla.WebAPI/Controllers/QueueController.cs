using Ayarla.Application.DTOs.Queue;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Enums;
using Ayarla.WebAPI.Authentication;
using Ayarla.WebAPI.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Ayarla.WebAPI.Controllers;

[ApiController]
[Route("api/queue")]
public sealed class QueueController : ControllerBase
{
    private readonly IQueueManager _queueManager;

    public QueueController(IQueueManager queueManager)
    {
        _queueManager = queueManager;
    }

    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Discovery)]
    [HttpGet("availability")]
    public async Task<ActionResult<QueueAvailabilityDto>> GetAvailability(
        [FromQuery] Guid businessId,
        [FromQuery] Guid employeeServiceId) =>
        Ok(await _queueManager.GetAvailabilityAsync(businessId, employeeServiceId));

    [Authorize(Policy = AuthorizationPolicies.QueueStaff)]
    [HttpGet("policy/{employeeServiceId:guid}")]
    public async Task<ActionResult<QueuePolicyDto?>> GetPolicy(Guid employeeServiceId) =>
        Ok(await _queueManager.GetPolicyAsync(
            User.GetRequiredUserId(),
            employeeServiceId,
            User.IsInRole(nameof(UserRole.BusinessOwner))));

    [Authorize(Policy = AuthorizationPolicies.QueueStaff)]
    [HttpPut("policy")]
    public async Task<ActionResult<QueuePolicyDto>> ConfigurePolicy(
        [FromBody] UpsertQueuePolicyDto request) =>
        Ok(await _queueManager.ConfigurePolicyAsync(
            User.GetRequiredUserId(),
            request,
            User.IsInRole(nameof(UserRole.BusinessOwner))));

    [Authorize(Policy = AuthorizationPolicies.QueueStaff)]
    [HttpDelete("policy/{employeeServiceId:guid}")]
    public async Task<IActionResult> DisablePolicy(Guid employeeServiceId)
    {
        await _queueManager.DisablePolicyAsync(
            User.GetRequiredUserId(),
            employeeServiceId,
            User.IsInRole(nameof(UserRole.BusinessOwner)));
        return NoContent();
    }

    [Authorize(Policy = AuthorizationPolicies.Customer)]
    [HttpPost("entries")]
    public async Task<ActionResult<QueueEntryDto>> Join([FromBody] JoinQueueDto request) =>
        Ok(await _queueManager.JoinAsync(User.GetRequiredUserId(), request));

    [Authorize(Policy = AuthorizationPolicies.Customer)]
    [HttpGet("entries/mine")]
    public async Task<ActionResult<IReadOnlyList<QueueEntryDto>>> GetMine() =>
        Ok(await _queueManager.GetCustomerEntriesAsync(User.GetRequiredUserId()));

    [Authorize(Policy = AuthorizationPolicies.Customer)]
    [HttpPut("entries/{queueEntryId:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid queueEntryId)
    {
        await _queueManager.CancelAsync(User.GetRequiredUserId(), queueEntryId);
        return NoContent();
    }
}

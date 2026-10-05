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
        [FromQuery] Guid employeeServiceId) => await ExecuteAsync(() =>
        _queueManager.GetAvailabilityAsync(businessId, employeeServiceId));

    [Authorize(Policy = AuthorizationPolicies.QueueStaff)]
    [HttpGet("policy/{employeeServiceId:guid}")]
    public async Task<ActionResult<QueuePolicyDto?>> GetPolicy(Guid employeeServiceId) =>
        await ExecuteAsync(() => _queueManager.GetPolicyAsync(
            User.GetRequiredUserId(),
            employeeServiceId,
            User.IsInRole(nameof(UserRole.BusinessOwner))));

    [Authorize(Policy = AuthorizationPolicies.QueueStaff)]
    [HttpPut("policy")]
    public async Task<ActionResult<QueuePolicyDto>> ConfigurePolicy(
        [FromBody] UpsertQueuePolicyDto request) =>
        await ExecuteAsync(() => _queueManager.ConfigurePolicyAsync(
            User.GetRequiredUserId(),
            request,
            User.IsInRole(nameof(UserRole.BusinessOwner))));

    [Authorize(Policy = AuthorizationPolicies.QueueStaff)]
    [HttpDelete("policy/{employeeServiceId:guid}")]
    public async Task<IActionResult> DisablePolicy(Guid employeeServiceId)
    {
        return await ExecuteNoContentAsync(() => _queueManager.DisablePolicyAsync(
            User.GetRequiredUserId(),
            employeeServiceId,
            User.IsInRole(nameof(UserRole.BusinessOwner))));
    }

    [Authorize(Policy = AuthorizationPolicies.Customer)]
    [HttpPost("entries")]
    public async Task<ActionResult<QueueEntryDto>> Join([FromBody] JoinQueueDto request) =>
        await ExecuteAsync(() => _queueManager.JoinAsync(User.GetRequiredUserId(), request));

    [Authorize(Policy = AuthorizationPolicies.Customer)]
    [HttpGet("entries/mine")]
    public async Task<ActionResult<IReadOnlyList<QueueEntryDto>>> GetMine() =>
        await ExecuteAsync(() =>
            _queueManager.GetCustomerEntriesAsync(User.GetRequiredUserId()));

    [Authorize(Policy = AuthorizationPolicies.Customer)]
    [HttpPut("entries/{queueEntryId:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid queueEntryId)
    {
        return await ExecuteNoContentAsync(() =>
            _queueManager.CancelAsync(User.GetRequiredUserId(), queueEntryId));
    }

    [Authorize(Policy = AuthorizationPolicies.QueueStaff)]
    [HttpGet("staff/entries")]
    public async Task<ActionResult<IReadOnlyList<StaffQueueEntryDto>>> GetStaffEntries(
        [FromQuery] DateOnly? date) =>
        await ExecuteAsync(() => _queueManager.GetStaffEntriesAsync(
            User.GetRequiredUserId(),
            date,
            User.IsInRole(nameof(UserRole.BusinessOwner))));

    [Authorize(Policy = AuthorizationPolicies.QueueStaff)]
    [HttpPost("staff/services/{employeeServiceId:guid}/call-next")]
    public async Task<ActionResult<StaffQueueEntryDto>> CallNext(Guid employeeServiceId) =>
        await ExecuteAsync(() => _queueManager.CallNextAsync(
            User.GetRequiredUserId(),
            employeeServiceId,
            User.IsInRole(nameof(UserRole.BusinessOwner))));

    [Authorize(Policy = AuthorizationPolicies.QueueStaff)]
    [HttpPut("staff/entries/{queueEntryId:guid}/start")]
    public async Task<ActionResult<StaffQueueEntryDto>> StartService(Guid queueEntryId) =>
        await ExecuteAsync(() => _queueManager.StartServiceAsync(
            User.GetRequiredUserId(),
            queueEntryId,
            User.IsInRole(nameof(UserRole.BusinessOwner))));

    [Authorize(Policy = AuthorizationPolicies.QueueStaff)]
    [HttpPut("staff/entries/{queueEntryId:guid}/complete")]
    public async Task<ActionResult<StaffQueueEntryDto>> CompleteService(Guid queueEntryId) =>
        await ExecuteAsync(() => _queueManager.CompleteServiceAsync(
            User.GetRequiredUserId(),
            queueEntryId,
            User.IsInRole(nameof(UserRole.BusinessOwner))));

    [Authorize(Policy = AuthorizationPolicies.QueueStaff)]
    [HttpPut("staff/entries/{queueEntryId:guid}/recall")]
    public async Task<ActionResult<StaffQueueEntryDto>> Recall(Guid queueEntryId) =>
        await ExecuteAsync(() => _queueManager.RecallAsync(
            User.GetRequiredUserId(), queueEntryId, User.IsInRole(nameof(UserRole.BusinessOwner))));

    [Authorize(Policy = AuthorizationPolicies.QueueStaff)]
    [HttpPut("staff/entries/{queueEntryId:guid}/no-show")]
    public async Task<ActionResult<StaffQueueEntryDto>> MarkNoShow(Guid queueEntryId) =>
        await ExecuteAsync(() => _queueManager.MarkNoShowAsync(
            User.GetRequiredUserId(), queueEntryId, User.IsInRole(nameof(UserRole.BusinessOwner))));

    [Authorize(Policy = AuthorizationPolicies.QueueStaff)]
    [HttpPut("staff/entries/{queueEntryId:guid}/return-to-queue")]
    public async Task<ActionResult<StaffQueueEntryDto>> ReturnToQueue(Guid queueEntryId) =>
        await ExecuteAsync(() => _queueManager.ReturnToQueueAsync(
            User.GetRequiredUserId(), queueEntryId, User.IsInRole(nameof(UserRole.BusinessOwner))));

    private async Task<ActionResult<T>> ExecuteAsync<T>(Func<Task<T>> operation)
    {
        return Ok(await operation());
    }

    private async Task<IActionResult> ExecuteNoContentAsync(Func<Task> operation)
    {
        await operation();
        return NoContent();
    }
}

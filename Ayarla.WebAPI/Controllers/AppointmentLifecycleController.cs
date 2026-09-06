using Ayarla.Application.DTOs.Appointment;
using Ayarla.Application.DTOs.Dashboard;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Enums;
using Ayarla.WebAPI.Authentication;
using Ayarla.WebAPI.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ayarla.WebAPI.Controllers;

[Authorize(Policy = AuthorizationPolicies.AppointmentStaff)]
[ApiController]
[Route("api/appointment-lifecycle")]
public sealed class AppointmentLifecycleController : ControllerBase
{
    private readonly IAppointmentLifecycleManager _lifecycleManager;

    public AppointmentLifecycleController(IAppointmentLifecycleManager lifecycleManager)
    {
        _lifecycleManager = lifecycleManager;
    }

    [HttpPut("{appointmentId:guid}/transition")]
    public async Task<ActionResult<TenantAppointmentDto>> Transition(
        Guid appointmentId,
        [FromBody] AppointmentLifecycleTransitionDto request,
        CancellationToken cancellationToken) => Ok(
        await _lifecycleManager.TransitionAsync(
            User.GetRequiredUserId(),
            User.IsInRole(nameof(UserRole.BusinessOwner)),
            appointmentId,
            request,
            cancellationToken));
}

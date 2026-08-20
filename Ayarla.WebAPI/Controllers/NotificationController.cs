using Ayarla.Application.DTOs.Notifications;
using Ayarla.Application.Interfaces.Notifications;
using Ayarla.WebAPI.Authentication;
using Ayarla.WebAPI.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ayarla.WebAPI.Controllers;

[Authorize(Policy = AuthorizationPolicies.Customer)]
[ApiController]
[Route("api/notifications")]
public sealed class NotificationController : ControllerBase
{
    private readonly IAppointmentReminderQueryService _queryService;

    public NotificationController(IAppointmentReminderQueryService queryService)
    {
        _queryService = queryService;
    }

    [HttpGet("appointment-reminders")]
    public async Task<ActionResult<IReadOnlyList<AppointmentReminderDto>>> GetAppointmentReminders(
        CancellationToken cancellationToken) =>
        Ok(await _queryService.GetForCustomerAsync(
            User.GetRequiredUserId(),
            cancellationToken));
}

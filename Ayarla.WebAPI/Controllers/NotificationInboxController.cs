using Ayarla.Application.DTOs.Notifications;
using Ayarla.Application.Interfaces.Notifications;
using Ayarla.WebAPI.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ayarla.WebAPI.Controllers;

[ApiController, Authorize, Route("api/notification-inbox")]
public sealed class NotificationInboxController(INotificationInboxService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<NotificationInboxPage>> List(string? cursor, CancellationToken cancellationToken, int limit = 30) =>
        Ok(await service.GetAsync(User.GetRequiredUserId(), cursor, limit, cancellationToken));

    [HttpGet("unread-count")]
    public async Task<ActionResult<object>> Unread(CancellationToken cancellationToken) =>
        Ok(new { count = await service.UnreadCountAsync(User.GetRequiredUserId(), cancellationToken) });

    [HttpPut("{notificationId:guid}/read")]
    public Task<IActionResult> Read(Guid notificationId, CancellationToken cancellationToken) =>
        MarkRead(notificationId, null, cancellationToken);

    [HttpPut("read-all")]
    public Task<IActionResult> ReadAll(CancellationToken cancellationToken) => MarkRead(null, null, cancellationToken);

    [HttpPut("conversations/{conversationId:guid}/read")]
    public Task<IActionResult> ReadConversation(Guid conversationId, CancellationToken cancellationToken) =>
        MarkRead(null, conversationId, cancellationToken);

    [HttpGet("preferences")]
    public async Task<ActionResult<IReadOnlyList<NotificationPreferenceDto>>> Preferences(CancellationToken cancellationToken) =>
        Ok(await service.PreferencesAsync(User.GetRequiredUserId(), cancellationToken));

    [HttpPut("preferences")]
    public async Task<IActionResult> UpdatePreference(NotificationPreferenceDto request, CancellationToken cancellationToken)
    {
        await service.UpdatePreferenceAsync(User.GetRequiredUserId(), request, cancellationToken);
        return NoContent();
    }

    private async Task<IActionResult> MarkRead(Guid? id, Guid? conversationId, CancellationToken cancellationToken)
    {
        await service.ReadAsync(User.GetRequiredUserId(), id, conversationId, cancellationToken);
        return NoContent();
    }
}

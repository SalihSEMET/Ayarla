using Ayarla.Application.DTOs.Notifications;

namespace Ayarla.Application.Interfaces.Notifications;

public interface INotificationInboxService
{
    Task<NotificationInboxPage> GetAsync(Guid userId, string? cursor, int limit, CancellationToken cancellationToken);
    Task<int> UnreadCountAsync(Guid userId, CancellationToken cancellationToken);
    Task ReadAsync(Guid userId, Guid? notificationId, Guid? conversationId, CancellationToken cancellationToken);
    Task<IReadOnlyList<NotificationPreferenceDto>> PreferencesAsync(Guid userId, CancellationToken cancellationToken);
    Task UpdatePreferenceAsync(Guid userId, NotificationPreferenceDto request, CancellationToken cancellationToken);
}

public interface INotificationRealtimeGateway
{
    Task SendAsync(NotificationInboxDto notification, string dataJson, CancellationToken cancellationToken);
}

public interface INotificationPresence
{
    bool IsOnline(Guid userId);
    void Connect(Guid userId, string connectionId);
    void Disconnect(Guid userId, string connectionId);
}

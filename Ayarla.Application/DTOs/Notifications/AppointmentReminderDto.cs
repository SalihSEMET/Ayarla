using Ayarla.Domain.Enums;

namespace Ayarla.Application.DTOs.Notifications;

public sealed class AppointmentReminderDto
{
    public Guid ReminderId { get; set; }
    public Guid AppointmentId { get; set; }
    public Guid BusinessId { get; set; }
    public string BusinessName { get; set; } = string.Empty;
    public string TimeZoneId { get; set; } = "Europe/Istanbul";
    public DateTimeOffset AppointmentStartAtUtc { get; set; }
    public AppointmentReminderType Type { get; set; }
    public ReminderDeliveryStatus Status { get; set; }
    public DateTimeOffset? DeliveredAtUtc { get; set; }
}

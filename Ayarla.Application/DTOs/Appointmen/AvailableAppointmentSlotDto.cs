namespace Ayarla.Application.DTOs.Appointment;

public class AvailableAppointmentSlotDto
{
    public DateTimeOffset StartAtUtc { get; set; }
    public DateTimeOffset EndAtUtc { get; set; }
}

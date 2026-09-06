using System.ComponentModel.DataAnnotations;

namespace Ayarla.Application.DTOs.Appointment;

public class CreateAppointmentDto
{
    [Required]
    public Guid BookingRequestId { get; set; }

    public Guid BusinessId { get; set; }
    public Guid EmployeeId { get; set; }
    public Guid EmployeeServiceId { get; set; }
    public DateTimeOffset StartAt { get; set; }

    [StringLength(1000)]
    public string? CustomerNote { get; set; }
}

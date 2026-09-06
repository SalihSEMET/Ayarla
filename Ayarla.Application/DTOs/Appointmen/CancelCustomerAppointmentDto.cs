using System.ComponentModel.DataAnnotations;

namespace Ayarla.Application.DTOs.Appointment;

public sealed class CancelCustomerAppointmentDto
{
    [Required]
    [StringLength(500, MinimumLength = 3)]
    public string Reason { get; set; } = string.Empty;
}

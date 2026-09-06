using System.ComponentModel.DataAnnotations;
using Ayarla.Domain.Enums;

namespace Ayarla.Application.DTOs.Appointment;

public sealed class AppointmentLifecycleTransitionDto
{
    public AppointmentLifecycleAction Action { get; set; }

    [StringLength(500, MinimumLength = 3)]
    public string? Reason { get; set; }
}

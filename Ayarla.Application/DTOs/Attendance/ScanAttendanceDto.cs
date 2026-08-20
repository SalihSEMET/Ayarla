using System.ComponentModel.DataAnnotations;

namespace Ayarla.Application.DTOs.Attendance;

public sealed class ScanAttendanceDto
{
    [Required]
    [StringLength(512, MinimumLength = 32)]
    public string Token { get; set; } = string.Empty;
}

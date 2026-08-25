using System.ComponentModel.DataAnnotations;

namespace Ayarla.Application.DTOs.Auth;

public class RefreshTokenDto
{
    [Required]
    [StringLength(512, MinimumLength = 32)]
    public string RefreshToken { get; set; } = string.Empty;
    [StringLength(100)]
    public string? DeviceInstallationId { get; set; }
}

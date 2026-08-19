using System.ComponentModel.DataAnnotations;

namespace Ayarla.Application.DTOs.Auth;

public class RefreshTokenDto
{
    [Required]
    public string RefreshToken { get; set; } = string.Empty;
}

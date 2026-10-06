using System.ComponentModel.DataAnnotations;

namespace Ayarla.Application.DTOs.Auth;
public class LoginDto
{
    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required]
    [StringLength(200, MinimumLength = 1)]
    public string Password { get; set; } = string.Empty;

    public Guid? TenantId { get; set; }
    [StringLength(100)]
    public string? MfaCode { get; set; }
}

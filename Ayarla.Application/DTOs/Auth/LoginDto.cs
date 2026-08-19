using System.ComponentModel.DataAnnotations;

namespace Ayarla.Application.DTOs.Auth;
public class LoginDto
{
    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;

    public Guid? TenantId { get; set; }
}

namespace Ayarla.Application.DTOs.Auth;

public class AuthResponseDto
{
    public string AccessToken { get; set; } = string.Empty;
    public string RefreshToken { get; set; } = string.Empty;
    public DateTime AccessTokenExpiresAtUtc { get; set; }
    public DateTime RefreshTokenExpiresAtUtc { get; set; }
    public Guid UserId { get; set; }
    public string Email { get; set; } = string.Empty;
    public bool EmailVerified { get; set; }
    public bool MfaEnabled { get; set; }
    public bool MfaVerified { get; set; }
    public bool BusinessOwnerAssuranceRequired { get; set; } = true;
    public bool IsTrustSuspended { get; set; }
    public Guid? TenantId { get; set; }
    public IReadOnlyCollection<string> Roles { get; set; } = Array.Empty<string>();
    public IReadOnlyCollection<TenantAccessDto> Tenants { get; set; } = Array.Empty<TenantAccessDto>();
}

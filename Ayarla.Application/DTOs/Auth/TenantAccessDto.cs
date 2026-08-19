namespace Ayarla.Application.DTOs.Auth;

public class TenantAccessDto
{
    public Guid TenantId { get; set; }
    public string TenantName { get; set; } = string.Empty;
    public IReadOnlyCollection<string> Roles { get; set; } = Array.Empty<string>();
}

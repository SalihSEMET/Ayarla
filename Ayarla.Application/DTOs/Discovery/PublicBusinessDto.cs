namespace Ayarla.Application.DTOs.Discovery;

public class PublicBusinessDto
{
    public Guid TenantId { get; set; }
    public string BusinessName { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string District { get; set; } = string.Empty;
    public string Neighborhood { get; set; } = string.Empty;
}
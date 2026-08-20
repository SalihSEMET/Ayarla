namespace Ayarla.Application.DTOs.Discovery;

public class PublicBusinessDto
{
    public Guid BusinessId { get; set; }
    public Guid TenantId { get; set; }
    public string BusinessName { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string District { get; set; } = string.Empty;
    public string Neighborhood { get; set; } = string.Empty;
    public string? LogoUrl { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public double AverageRating { get; set; }
    public int ReviewCount { get; set; }
    public double? DistanceKilometers { get; set; }
    public bool IsOpenNow { get; set; }
}

namespace Ayarla.Application.DTOs.Discovery;

public sealed class PublicBusinessDetailDto
{
    public Guid BusinessId { get; set; }
    public string BusinessName { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string District { get; set; } = string.Empty;
    public string Neighborhood { get; set; } = string.Empty;
    public string Street { get; set; } = string.Empty;
    public string AddressDetail { get; set; } = string.Empty;
    public string TimeZoneId { get; set; } = string.Empty;
    public string? LogoUrl { get; set; }
    public string CategoryId { get; set; } = "other";
    public string Description { get; set; } = "";
    public string? Phone { get; set; }
    public string? WebsiteUrl { get; set; }
    public string? InstagramUrl { get; set; }
    public string[] Amenities { get; set; } = [];
    public IReadOnlyList<MediaItemDto> Media { get; set; } = [];
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public double AverageRating { get; set; }
    public int ReviewCount { get; set; }
    public bool IsOpenNow { get; set; }
    public IReadOnlyList<PublicBusinessOpeningHourDto> OpeningHours { get; set; } = [];
    public IReadOnlyList<PublicEmployeeDto> Employees { get; set; } = [];
}

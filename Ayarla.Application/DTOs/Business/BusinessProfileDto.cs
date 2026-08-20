namespace Ayarla.Application.DTOs.Business;

public sealed class BusinessProfileDto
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
    public List<BusinessOpeningHourInputDto> OpeningHours { get; set; } = [];
}

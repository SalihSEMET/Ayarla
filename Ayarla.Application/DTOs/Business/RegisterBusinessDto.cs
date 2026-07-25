namespace Ayarla.Application.DTOs.Business;

public class RegisterBusinessDto
{
    public string OwnerFirstName { get; set; } = string.Empty;
    public string OwnerLastName { get; set; } = string.Empty;
    public string OwnerEmail { get; set; } = string.Empty;
    public string OwnerPassword { get; set; } = string.Empty;
    //
    public string BusinessName { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    //
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string City { get; set; } = string.Empty;
    public string District { get; set; } = string.Empty;
    public string Neighborhood { get; set; } = string.Empty;
    public string Street { get; set; } = string.Empty;
    public string AddressDetail { get; set; } = string.Empty;
}
using System.ComponentModel.DataAnnotations;

namespace Ayarla.Application.DTOs.Business;

public class RegisterBusinessDto
{
    [Required]
    [StringLength(100, MinimumLength = 2)]
    public string OwnerFirstName { get; set; } = string.Empty;

    [Required]
    [StringLength(100, MinimumLength = 2)]
    public string OwnerLastName { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    public string OwnerEmail { get; set; } = string.Empty;

    [Required]
    [StringLength(200, MinimumLength = 10)]
    public string OwnerPassword { get; set; } = string.Empty;

    [Required]
    [StringLength(200, MinimumLength = 2)]
    public string BusinessName { get; set; } = string.Empty;

    [Required]
    [StringLength(100, MinimumLength = 2)]
    public string Category { get; set; } = string.Empty;

    [Range(-90, 90)]
    public double Latitude { get; set; }

    [Range(-180, 180)]
    public double Longitude { get; set; }

    [Required]
    [StringLength(100)]
    public string City { get; set; } = string.Empty;

    [Required]
    [StringLength(100)]
    public string District { get; set; } = string.Empty;

    [Required]
    [StringLength(150)]
    public string Neighborhood { get; set; } = string.Empty;

    [Required]
    [StringLength(200)]
    public string Street { get; set; } = string.Empty;

    [Required]
    [StringLength(500)]
    public string AddressDetail { get; set; } = string.Empty;

    [Required]
    [StringLength(100)]
    public string TimeZoneId { get; set; } = "Europe/Istanbul";
}

using System.ComponentModel.DataAnnotations;

namespace Ayarla.Application.DTOs.Business;

public class RegisterBusinessDto
{
    public Guid ApplicationId { get; set; }
    [StringLength(64)] public string? MfaCode { get; set; }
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

    [Range(1, 81)]
    public int ProvinceId { get; set; }

    [Range(1, int.MaxValue)]
    public int DistrictId { get; set; }

    [Range(1, int.MaxValue)]
    public int NeighborhoodId { get; set; }

    [Required]
    [StringLength(200)]
    public string Street { get; set; } = string.Empty;

    [Required]
    [StringLength(500)]
    public string AddressDetail { get; set; } = string.Empty;

    [Required]
    [StringLength(8192, MinimumLength = 20)]
    public string LocationVerificationToken { get; set; } = string.Empty;
}

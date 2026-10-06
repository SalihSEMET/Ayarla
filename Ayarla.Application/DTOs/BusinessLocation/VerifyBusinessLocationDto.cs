using System.ComponentModel.DataAnnotations;

namespace Ayarla.Application.DTOs.BusinessLocation;

public sealed class VerifyBusinessLocationDto
{
    public Guid ApplicationId { get; init; }
    [Required, EmailAddress, StringLength(320)] public string OwnerEmail { get; init; } = string.Empty;
    [Range(1, 81)]
    public int ProvinceId { get; init; }

    [Range(1, int.MaxValue)]
    public int DistrictId { get; init; }

    [Range(1, int.MaxValue)]
    public int NeighborhoodId { get; init; }

    [Required]
    [StringLength(200, MinimumLength = 2)]
    public string Street { get; init; } = string.Empty;

    [Required]
    [StringLength(500, MinimumLength = 2)]
    public string AddressDetail { get; init; } = string.Empty;

    [Range(-90, 90)]
    public double DeviceLatitude { get; init; }

    [Range(-180, 180)]
    public double DeviceLongitude { get; init; }

    [Range(0, 5000)]
    public double DeviceAccuracyMeters { get; init; }
}

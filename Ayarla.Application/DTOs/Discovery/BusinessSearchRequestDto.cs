using System.ComponentModel.DataAnnotations;

namespace Ayarla.Application.DTOs.Discovery;

public sealed class BusinessSearchRequestDto
{
    [StringLength(200)]
    public string? Search { get; set; }

    [StringLength(100)]
    public string? Category { get; set; }
    [StringLength(40)]
    public string? CategoryId { get; set; }
    [Range(0, 5)]
    public double? MinimumRating { get; set; }

    [StringLength(100)]
    public string? City { get; set; }

    [StringLength(100)]
    public string? District { get; set; }

    [Range(-90, 90)]
    public double? Latitude { get; set; }

    [Range(-180, 180)]
    public double? Longitude { get; set; }

    [Range(0.1, 100)]
    public double? RadiusKilometers { get; set; }

    public bool OpenNow { get; set; }
    public BusinessSortOption Sort { get; set; } = BusinessSortOption.Recommended;

    [Range(1, int.MaxValue)]
    public int Page { get; set; } = 1;

    [Range(1, 50)]
    public int PageSize { get; set; } = 20;
}

using Ayarla.Domain.Common;
using Ayarla.Domain.Enums;
using NetTopologySuite.Geometries;

namespace Ayarla.Domain.Entities.Shared;

public class Business : BaseEntity
{
    public BusinessVerificationStatus VerificationStatus { get; set; } = BusinessVerificationStatus.PendingVerification;
    public string? VerificationReason { get; set; }
    public Guid? VerifiedBy { get; set; }
    public DateTime? VerificationChangedAtUtc { get; set; }
    public string? VerificationEvidence { get; set; }
    public string? VerificationAppeal { get; set; }
    public byte[] TrustRowVersion { get; set; } = [];
    public Guid TenantId { get; set; }
    public Tenant Tenant { get; set; } = null!;
    public Guid OwnerId { get; set; }
    public AppUser Owner { get; set; } = null!;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string CategoryId { get; set; } = "other";
    public string Description { get; set; } = "";
    public string? Phone { get; set; }
    public string? WebsiteUrl { get; set; }
    public string? InstagramUrl { get; set; }
    public string Amenities { get; set; } = "";
    public Point Location { get; set; } = null!;
    public string City { get; set; } = string.Empty;
    public string District { get; set; } = string.Empty;
    public string Neighborhood { get; set; } = string.Empty;
    public string Street { get; set; } = string.Empty;
    public string AddressDetail { get; set; } = string.Empty;
    public string TimeZoneId { get; set; } = "Europe/Istanbul";
    public string? LogoUrl { get; set; }
    public double AverageRating { get; set; }
    public int ReviewCount { get; set; }
    public ICollection<BusinessOpeningHour> OpeningHours { get; set; } = new List<BusinessOpeningHour>();
}

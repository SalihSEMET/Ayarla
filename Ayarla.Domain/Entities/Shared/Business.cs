using Ayarla.Domain.Common;
using Ayarla.Domain.Enums;

namespace Ayarla.Domain.Entities.Shared;
public class Business : BaseEntity
{
    public Guid TenantId { get; set; }
    public Tenant Tenant { get; set; } = null!;
    public Guid OwnerId { get; set; }
    public AppUser Owner { get; set; } = null!;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string City { get; set; } = string.Empty;
    public string District { get; set; } = string.Empty;
    public string Neighborhood { get; set; } = string.Empty;
    public string Street { get; set; } = string.Empty;
    public string AddressDetail { get; set; } = string.Empty;
    public string TimeZoneId { get; set; } = "Europe/Istanbul";
    public string? LogoUrl { get; set; }
    public double AvarageRating { get; set; } = 0.0;
    public SubscriptionPlan SubscriptionPlan {get; set;} = SubscriptionPlan.Basic;
}

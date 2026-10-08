using Ayarla.Domain.Common;

namespace Ayarla.Domain.Entities.Shared;

// Account-owned records deliberately have no tenant query filter: their owner is the customer.
public sealed class CustomerBusinessBookmark : BaseEntity
{
    public Guid UserId { get; set; }
    public Guid BusinessId { get; set; }
    public bool IsFavorite { get; set; }
    public DateTime? ViewedAtUtc { get; set; }
}
public sealed class CustomerSavedSearch : BaseEntity
{
    public Guid UserId { get; set; }
    public string Name { get; set; } = "";
    public string FiltersJson { get; set; } = "{}";
}
public sealed class SlotWaitlistEntry : BaseEntity
{
    public Guid CustomerId { get; set; }
    public Guid BusinessId { get; set; }
    public Guid TenantId { get; set; }
    public Guid EmployeeId { get; set; }
    public Guid ServiceId { get; set; }
    public DateOnly Date { get; set; }
    // 1=waiting, 2=notified (not reserved), 3=cancelled, 4=expired/unavailable.
    public int Status { get; set; } = 1;
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? NotifiedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
public sealed class MarketplaceMedia : BaseEntity
{
    public Guid TenantId { get; set; }
    public Guid BusinessId { get; set; }
    public Guid? EmployeeId { get; set; }
    // logo, cover, gallery, employee. No caller-controlled file path or external URL.
    public string Kind { get; set; } = "";
    public string ContentType { get; set; } = "image/jpeg";
    public byte[] Content { get; set; } = [];
}

using Ayarla.Domain.Common;

namespace Ayarla.Domain.Entities.Tenant;

public enum AvailabilityExceptionKind { Break = 1, Leave = 2, BusinessClosure = 3 }

public sealed class AvailabilityException : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; private set; }
    public Guid? EmployeeId { get; private set; }
    public AvailabilityExceptionKind Kind { get; private set; }
    public DateTime StartsAtUtc { get; private set; }
    public DateTime EndsAtUtc { get; private set; }
    public string Reason { get; private set; } = string.Empty;

    public static AvailabilityException Create(Guid tenantId, Guid? employeeId,
        AvailabilityExceptionKind kind, DateTime start, DateTime end, string reason)
    {
        if (tenantId == Guid.Empty || employeeId == Guid.Empty || !Enum.IsDefined(kind) ||
            (kind == AvailabilityExceptionKind.BusinessClosure) != (employeeId is null) ||
            start.Kind != DateTimeKind.Utc || end.Kind != DateTimeKind.Utc || end <= start ||
            string.IsNullOrWhiteSpace(reason) || reason.Trim().Length is < 3 or > 500)
            throw new ArgumentException("Invalid availability exception.");
        return new() { TenantId = tenantId, EmployeeId = employeeId, Kind = kind,
            StartsAtUtc = start, EndsAtUtc = end, Reason = reason.Trim() };
    }

    public bool Overlaps(DateTime start, DateTime end) => IsActive && StartsAtUtc < end && EndsAtUtc > start;
}

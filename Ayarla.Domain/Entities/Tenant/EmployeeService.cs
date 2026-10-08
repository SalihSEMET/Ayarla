using Ayarla.Domain.Common;
using Ayarla.Domain.Enums;
using SharedTenant = Ayarla.Domain.Entities.Shared.Tenant;

namespace Ayarla.Domain.Entities.Tenant;

public class EmployeeService : BaseEntity, ITenantOwned
{
    private EmployeeService()
    {
    }

    public Guid TenantId { get; private set; }
    public SharedTenant Tenant { get; private set; } = null!;
    public Guid EmployeeId { get; private set; }
    public Employee Employee { get; private set; } = null!;
    public string ServiceName { get; private set; } = string.Empty;
    public string Description { get; set; } = "";
    public int ProposedDurationInMinutes { get; private set; }
    public int ProposedBufferInMinutes { get; private set; }
    public int? DurationInMinutes { get; private set; }
    public int? BufferInMinutes { get; private set; }
    public decimal? Price { get; private set; }
    public ServiceApprovalStatus ApprovalStatus { get; private set; }
    public string? RejectionReason { get; private set; }
    public ICollection<Appointment> Appointments { get; private set; } = new List<Appointment>();
    public EmployeeQueuePolicy? QueuePolicy { get; private set; }
    public ICollection<QueueEntry> QueueEntries { get; private set; } = new List<QueueEntry>();

    public static EmployeeService Propose(
        Guid tenantId,
        Guid employeeId,
        string serviceName,
        int proposedDurationInMinutes,
        int proposedBufferInMinutes)
    {
        ValidateIdentity(tenantId, employeeId, serviceName);
        ValidateTiming(proposedDurationInMinutes, proposedBufferInMinutes);

        return new EmployeeService
        {
            TenantId = tenantId,
            EmployeeId = employeeId,
            ServiceName = serviceName.Trim(),
            ProposedDurationInMinutes = proposedDurationInMinutes,
            ProposedBufferInMinutes = proposedBufferInMinutes,
            ApprovalStatus = ServiceApprovalStatus.Pending
        };
    }

    public static EmployeeService CreateApproved(
        Guid tenantId,
        Guid employeeId,
        string serviceName,
        int durationInMinutes,
        int bufferInMinutes,
        decimal price)
    {
        var service = Propose(
            tenantId,
            employeeId,
            serviceName,
            durationInMinutes,
            bufferInMinutes);
        service.Approve(durationInMinutes, bufferInMinutes, price);
        return service;
    }

    public void UpdateProposal(
        string serviceName,
        int proposedDurationInMinutes,
        int proposedBufferInMinutes)
    {
        ValidateIdentity(TenantId, EmployeeId, serviceName);
        ValidateTiming(proposedDurationInMinutes, proposedBufferInMinutes);

        ServiceName = serviceName.Trim();
        ProposedDurationInMinutes = proposedDurationInMinutes;
        ProposedBufferInMinutes = proposedBufferInMinutes;
        DurationInMinutes = null;
        BufferInMinutes = null;
        Price = null;
        ApprovalStatus = ServiceApprovalStatus.Pending;
        RejectionReason = null;
        UpdatedAt = DateTime.UtcNow;
    }

    public void Approve(int durationInMinutes, int bufferInMinutes, decimal price)
    {
        ValidateTiming(durationInMinutes, bufferInMinutes);
        if (price < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(price), "Price cannot be negative.");
        }

        DurationInMinutes = durationInMinutes;
        BufferInMinutes = bufferInMinutes;
        Price = price;
        ApprovalStatus = ServiceApprovalStatus.Approved;
        RejectionReason = null;
        UpdatedAt = DateTime.UtcNow;
    }

    public void Reject(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException("A rejection reason is required.", nameof(reason));
        }

        DurationInMinutes = null;
        BufferInMinutes = null;
        Price = null;
        ApprovalStatus = ServiceApprovalStatus.Rejected;
        RejectionReason = reason.Trim();
        UpdatedAt = DateTime.UtcNow;
    }

    private static void ValidateIdentity(Guid tenantId, Guid employeeId, string serviceName)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("Tenant ID is required.", nameof(tenantId));
        }

        if (employeeId == Guid.Empty)
        {
            throw new ArgumentException("Employee ID is required.", nameof(employeeId));
        }

        if (string.IsNullOrWhiteSpace(serviceName))
        {
            throw new ArgumentException("Service name is required.", nameof(serviceName));
        }
    }

    private static void ValidateTiming(int durationInMinutes, int bufferInMinutes)
    {
        if (durationInMinutes is < 5 or > 1440)
        {
            throw new ArgumentOutOfRangeException(
                nameof(durationInMinutes),
                "Service duration must be between 5 and 1440 minutes.");
        }

        if (bufferInMinutes is < 0 or > 240)
        {
            throw new ArgumentOutOfRangeException(
                nameof(bufferInMinutes),
                "Buffer duration must be between 0 and 240 minutes.");
        }
    }
}

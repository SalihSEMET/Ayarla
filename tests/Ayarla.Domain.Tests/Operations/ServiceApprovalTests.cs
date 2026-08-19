using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;

namespace Ayarla.Domain.Tests.Operations;

public class ServiceApprovalTests
{
    [Fact]
    public void Employee_profile_requires_tenant_user_and_title()
    {
        Assert.Throws<ArgumentException>(() =>
            Employee.Create(Guid.Empty, Guid.CreateVersion7(), "Stylist"));
        Assert.Throws<ArgumentException>(() =>
            Employee.Create(Guid.CreateVersion7(), Guid.Empty, "Stylist"));
        Assert.Throws<ArgumentException>(() =>
            Employee.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), " "));
    }

    [Fact]
    public void Employee_proposal_starts_pending_without_bookable_values()
    {
        var service = EmployeeService.Propose(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            "Haircut",
            35,
            10);

        Assert.Equal(ServiceApprovalStatus.Pending, service.ApprovalStatus);
        Assert.Equal(35, service.ProposedDurationInMinutes);
        Assert.Equal(10, service.ProposedBufferInMinutes);
        Assert.Null(service.DurationInMinutes);
        Assert.Null(service.BufferInMinutes);
        Assert.Null(service.Price);
    }

    [Fact]
    public void Manager_approval_sets_bookable_duration_buffer_and_price()
    {
        var service = EmployeeService.Propose(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            "Haircut",
            35,
            10);

        service.Approve(40, 15, 750m);

        Assert.Equal(ServiceApprovalStatus.Approved, service.ApprovalStatus);
        Assert.Equal(40, service.DurationInMinutes);
        Assert.Equal(15, service.BufferInMinutes);
        Assert.Equal(750m, service.Price);
        Assert.Null(service.RejectionReason);
    }

    [Fact]
    public void Updated_proposal_returns_approved_service_to_pending()
    {
        var service = EmployeeService.CreateApproved(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            "Haircut",
            30,
            5,
            500m);

        service.UpdateProposal("Haircut and wash", 45, 10);

        Assert.Equal(ServiceApprovalStatus.Pending, service.ApprovalStatus);
        Assert.Null(service.DurationInMinutes);
        Assert.Null(service.BufferInMinutes);
        Assert.Null(service.Price);
    }

    [Fact]
    public void Rejected_proposal_requires_a_reason_and_is_not_bookable()
    {
        var service = EmployeeService.Propose(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            "Haircut",
            30,
            5);

        Assert.Throws<ArgumentException>(() => service.Reject(" "));

        service.Reject("Duration needs revision.");

        Assert.Equal(ServiceApprovalStatus.Rejected, service.ApprovalStatus);
        Assert.Equal("Duration needs revision.", service.RejectionReason);
        Assert.Null(service.DurationInMinutes);
        Assert.Null(service.Price);
    }
}

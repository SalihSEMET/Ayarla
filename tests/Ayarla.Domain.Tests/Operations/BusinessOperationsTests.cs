using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;

namespace Ayarla.Domain.Tests.Operations;

// Specifications for the final test stage; not executed during step 8 development.
public sealed class BusinessOperationsTests
{
    private static readonly DateTime Now = new(2030, 1, 1, 9, 0, 0, DateTimeKind.Utc);
    private static Appointment Approved()
    {
        var start = Now.AddDays(2);
        var appointment = Appointment.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            start, start.AddMinutes(30), start.AddMinutes(45), 100, null, Now, Now.AddHours(1));
        appointment.TransitionTo(AppointmentLifecycleAction.Approve, AppointmentActorType.BusinessOwner,
            Guid.NewGuid(), AppointmentStatusReason.Approved, null, Now);
        return appointment;
    }
    [Fact]
    public void CustomerMoveReturnsApprovedAppointmentToPending()
    {
        var appointment = Approved(); var start = Now.AddDays(3); var request = Guid.NewGuid();
        var history = appointment.Reschedule(start, start.AddMinutes(30), start.AddMinutes(45), Now.AddHours(1),
            request, true, Now, appointment.CustomerId, "Plans changed");
        Assert.Equal(AppointmentStatus.Pending, appointment.Status);
        Assert.Equal(AppointmentStatusReason.Rescheduled, history!.Reason);
        Assert.Equal(request, appointment.LastRescheduleRequestId);
        Assert.Equal(start, appointment.StartAtUtc);
    }
    [Fact]
    public void StaffMoveRetainsApprovalAndPrice()
    {
        var appointment = Approved(); var start = Now.AddDays(3);
        var history = appointment.Reschedule(start, start.AddMinutes(30), start.AddMinutes(45), Now.AddHours(1),
            Guid.NewGuid(), false, Now, Guid.NewGuid(), "Customer requested another time");
        Assert.Null(history);
        Assert.Equal(AppointmentStatus.Approved, appointment.Status);
        Assert.Equal(100m, appointment.TotalPrice);
    }
    [Fact]
    public void ExceptionOverlapIsHalfOpen()
    {
        var row = AvailabilityException.Create(Guid.NewGuid(), Guid.NewGuid(), AvailabilityExceptionKind.Break, Now, Now.AddHours(1), "Lunch break");
        Assert.False(row.Overlaps(Now.AddHours(-1), Now));
        Assert.False(row.Overlaps(Now.AddHours(1), Now.AddHours(2)));
        Assert.True(row.Overlaps(Now.AddMinutes(59), Now.AddHours(2)));
    }
    [Theory]
    [InlineData(AvailabilityExceptionKind.Break, false)]
    [InlineData(AvailabilityExceptionKind.BusinessClosure, true)]
    public void ExceptionScopeCannotBeConfused(AvailabilityExceptionKind kind, bool employeeScoped)
    {
        Assert.Throws<ArgumentException>(() => AvailabilityException.Create(Guid.NewGuid(), employeeScoped ? Guid.NewGuid() : null,
            kind, Now, Now.AddHours(1), "Closed interval"));
    }
    [Fact]
    public void EmployeeStartsWithoutDelegatedPermissionsAndRejectsUnknownBits()
    {
        var employee = Employee.Create(Guid.NewGuid(), Guid.NewGuid(), "Stylist");
        Assert.Equal(BusinessPermission.None, employee.OperationPermissions);
        Assert.Throws<ArgumentException>(() => employee.SetOperationPermissions((BusinessPermission)16, Now));
    }
}

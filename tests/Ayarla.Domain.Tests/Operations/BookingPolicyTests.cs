using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Ayarla.Domain.Scheduling;

namespace Ayarla.Domain.Tests.Operations;

public class BookingPolicyTests
{
    [Fact]
    public void Availability_includes_buffer_when_detecting_overlap()
    {
        var day = new DateTime(2026, 8, 20, 9, 0, 0, DateTimeKind.Utc);
        var slots = AvailabilityCalculator.Calculate(
            day,
            day.AddHours(2),
            durationInMinutes: 30,
            bufferInMinutes: 15,
            [new BookingWindow(day.AddHours(1), day.AddMinutes(105))]);

        Assert.Contains(slots, slot => slot.StartAtUtc == day.AddMinutes(15));
        Assert.DoesNotContain(slots, slot => slot.StartAtUtc == day.AddMinutes(30));
        Assert.DoesNotContain(slots, slot => slot.StartAtUtc == day.AddMinutes(45));
    }

    [Fact]
    public void Availability_requires_service_and_buffer_to_fit_schedule()
    {
        var day = new DateTime(2026, 8, 20, 9, 0, 0, DateTimeKind.Utc);

        var slots = AvailabilityCalculator.Calculate(
            day,
            day.AddHours(1),
            durationInMinutes: 45,
            bufferInMinutes: 15,
            []);

        var slot = Assert.Single(slots);
        Assert.Equal(day, slot.StartAtUtc);
        Assert.Equal(day.AddMinutes(45), slot.EndAtUtc);
        Assert.Equal(day.AddHours(1), slot.ReservedUntilUtc);
    }

    [Fact]
    public void Appointment_requires_utc_and_enforces_status_transitions()
    {
        var start = new DateTime(2026, 8, 20, 9, 0, 0, DateTimeKind.Utc);
        var createdAt = start.AddDays(-1);
        var customerId = Guid.CreateVersion7();
        var ownerId = Guid.CreateVersion7();
        var employeeUserId = Guid.CreateVersion7();
        var appointment = Appointment.Create(
            Guid.CreateVersion7(),
            customerId,
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            start,
            start.AddMinutes(30),
            start.AddMinutes(40),
            500m,
            null,
            createdAt,
            start);

        Assert.Throws<InvalidOperationException>(() =>
            appointment.TransitionTo(
                AppointmentLifecycleAction.Complete,
                AppointmentActorType.Employee,
                employeeUserId,
                AppointmentStatusReason.ServiceCompleted,
                reasonNote: null,
                start));

        appointment.TransitionTo(
            AppointmentLifecycleAction.Approve,
            AppointmentActorType.BusinessOwner,
            ownerId,
            AppointmentStatusReason.Approved,
            reasonNote: null,
            createdAt.AddHours(1));
        appointment.TransitionTo(
            AppointmentLifecycleAction.CheckIn,
            AppointmentActorType.Employee,
            employeeUserId,
            AppointmentStatusReason.CheckedIn,
            reasonNote: null,
            start);
        appointment.TransitionTo(
            AppointmentLifecycleAction.StartService,
            AppointmentActorType.Employee,
            employeeUserId,
            AppointmentStatusReason.ServiceStarted,
            reasonNote: null,
            start);
        appointment.TransitionTo(
            AppointmentLifecycleAction.Complete,
            AppointmentActorType.Employee,
            employeeUserId,
            AppointmentStatusReason.ServiceCompleted,
            reasonNote: null,
            start.AddMinutes(30));

        Assert.Equal(AppointmentStatus.Completed, appointment.Status);
        Assert.False(appointment.BlocksAvailability);
    }

    [Fact]
    public void Employee_schedule_rejects_invalid_window()
    {
        Assert.Throws<ArgumentException>(() => EmployeeSchedule.Create(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            new DateOnly(2026, 8, 20),
            new TimeOnly(18, 0),
            new TimeOnly(9, 0)));
    }
}

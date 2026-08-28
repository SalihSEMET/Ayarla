using Ayarla.Application.DTOs.Dashboard;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public sealed class DashboardManager : IDashboardManager
{
    private readonly AppDbContext _context;
    private readonly TimeProvider _timeProvider;

    public DashboardManager(AppDbContext context, TimeProvider timeProvider)
    {
        _context = context;
        _timeProvider = timeProvider;
    }

    public async Task<List<TenantAppointmentDto>> GetAppointmentsAsync()
    {
        EnsureTenantContext();

        return await _context.Appointments
            .AsNoTracking()
            .OrderByDescending(appointment => appointment.StartAtUtc)
            .Select(appointment => new TenantAppointmentDto
            {
                Id = appointment.Id,
                CustomerName = appointment.Customer.FirstName + " " + appointment.Customer.LastName,
                EmployeeName = appointment.Employee.User.FirstName + " " + appointment.Employee.User.LastName,
                ServiceName = appointment.EmployeeService.ServiceName,
                StartAtUtc = appointment.StartAtUtc,
                EndAtUtc = appointment.EndAtUtc,
                Status = (int)appointment.Status,
                TotalPrice = appointment.TotalPrice,
                CustomerNote = appointment.CustomerNote
            })
            .ToListAsync();
    }

    public async Task<bool> UpdateAppointmentStatusAsync(Guid appointmentId, int newStatus)
    {
        EnsureTenantContext();
        if (!Enum.IsDefined((AppointmentStatus)newStatus))
        {
            throw new RequestValidationException("Appointment status is invalid.");
        }

        var appointment = await _context.Appointments.SingleOrDefaultAsync(item => item.Id == appointmentId);
        if (appointment is null)
        {
            throw new ResourceNotFoundException("Appointment not found.");
        }

        try
        {
            appointment.TransitionTo(
                (AppointmentStatus)newStatus,
                _timeProvider.GetUtcNow().UtcDateTime);
        }
        catch (InvalidOperationException exception)
        {
            throw new ConflictException(exception.Message, exception);
        }
        if ((AppointmentStatus)newStatus is AppointmentStatus.Canceled or AppointmentStatus.NoShow)
        {
            var changedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;
            var reminders = await _context.AppointmentReminders
                .Where(reminder =>
                    reminder.AppointmentId == appointment.Id &&
                    reminder.Status != ReminderDeliveryStatus.Delivered &&
                    reminder.Status != ReminderDeliveryStatus.Suppressed)
                .ToListAsync();
            foreach (var reminder in reminders)
            {
                reminder.Suppress(changedAtUtc);
            }
        }
        await _context.SaveChangesAsync();
        return true;
    }

    private void EnsureTenantContext()
    {
        if (!_context.TenantId.HasValue)
        {
            throw new ForbiddenException("A tenant context is required for this operation.");
        }
    }
}

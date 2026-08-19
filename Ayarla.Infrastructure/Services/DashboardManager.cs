using Ayarla.Application.DTOs.Dashboard;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public sealed class DashboardManager : IDashboardManager
{
    private readonly AppDbContext _context;

    public DashboardManager(AppDbContext context)
    {
        _context = context;
    }

    public async Task<List<TenantAppointmentDto>> GetAppointmentsAsync()
    {
        EnsureTenantContext();

        return await _context.Appointments
            .AsNoTracking()
            .OrderByDescending(appointment => appointment.StartTime)
            .Select(appointment => new TenantAppointmentDto
            {
                Id = appointment.Id,
                CustomerName = appointment.Customer.FirstName + " " + appointment.Customer.LastName,
                EmployeeName = appointment.Employee.User.FirstName + " " + appointment.Employee.User.LastName,
                ServiceName = appointment.EmployeeService.ServiceName,
                StartTime = appointment.StartTime,
                EndTime = appointment.EndTime,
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
            throw new ArgumentOutOfRangeException(nameof(newStatus), "Appointment status is invalid.");
        }

        var appointment = await _context.Appointments.SingleOrDefaultAsync(item => item.Id == appointmentId);
        if (appointment is null)
        {
            return false;
        }

        appointment.Status = (AppointmentStatus)newStatus;
        appointment.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        return true;
    }

    private void EnsureTenantContext()
    {
        if (!_context.TenantId.HasValue)
        {
            throw new UnauthorizedAccessException("A tenant context is required for this operation.");
        }
    }
}

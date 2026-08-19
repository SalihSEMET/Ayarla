using Ayarla.Application.DTOs.Appointment;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using EmployeeServiceEntity = Ayarla.Domain.Entities.Tenant.EmployeeService;

namespace Ayarla.Infrastructure.Services;

public sealed class AppointmentManager : IAppointmentManager
{
    private static readonly AppointmentStatus[] BlockingStatuses =
        [AppointmentStatus.Pending, AppointmentStatus.Approved];

    private readonly AppDbContext _context;

    public AppointmentManager(AppDbContext context)
    {
        _context = context;
    }

    public async Task<List<string>> GetAvailableTimeSlotsAsync(
        Guid tenantId,
        Guid employeeId,
        Guid serviceId,
        DateTime date)
    {
        var service = await GetBookableServiceAsync(tenantId, employeeId, serviceId);
        var shift = await _context.EmployeeShiftLogs
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(item =>
                item.TenantId == tenantId &&
                item.EmployeeId == employeeId &&
                item.ShiftDate == date.Date &&
                item.IsActive)
            .OrderBy(item => item.StartTime)
            .FirstOrDefaultAsync()
            ?? throw new InvalidOperationException("The employee has no active shift on this date.");

        var dayStart = date.Date;
        var dayEnd = dayStart.AddDays(1);
        var existingAppointments = await _context.Appointments
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(appointment =>
                appointment.TenantId == tenantId &&
                appointment.EmployeeId == employeeId &&
                appointment.StartTime >= dayStart &&
                appointment.StartTime < dayEnd &&
                BlockingStatuses.Contains(appointment.Status) &&
                appointment.IsActive)
            .Select(appointment => new { appointment.StartTime, appointment.EndTime })
            .ToListAsync();

        var availableSlots = new List<string>();
        var currentTime = shift.StartTime;
        var duration = TimeSpan.FromMinutes(service.DurationInMinutes!.Value);
        while (currentTime.Add(duration) <= shift.EndTime)
        {
            var slotStart = dayStart.Add(currentTime);
            var slotEnd = slotStart.Add(duration);
            if (existingAppointments.All(appointment =>
                    slotStart >= appointment.EndTime || slotEnd <= appointment.StartTime))
            {
                availableSlots.Add(currentTime.ToString(@"hh\:mm"));
            }

            currentTime = currentTime.Add(TimeSpan.FromMinutes(15));
        }

        return availableSlots;
    }

    public async Task<Guid> CreateAppointmentAsync(Guid customerId, CreateAppointmentDto request)
    {
        var availableSlots = await GetAvailableTimeSlotsAsync(
            request.TenantId,
            request.EmployeeId,
            request.EmployeeServiceId,
            request.AppointmentDate);
        if (!availableSlots.Contains(request.StartTime.ToString(@"hh\:mm"), StringComparer.Ordinal))
        {
            throw new InvalidOperationException("The selected time is no longer available.");
        }

        var service = await GetBookableServiceAsync(
            request.TenantId,
            request.EmployeeId,
            request.EmployeeServiceId);
        var startTime = request.AppointmentDate.Date.Add(request.StartTime);
        var appointment = new Appointment
        {
            TenantId = request.TenantId,
            CustomerId = customerId,
            EmployeeId = request.EmployeeId,
            EmployeeServiceId = request.EmployeeServiceId,
            StartTime = startTime,
            EndTime = startTime.AddMinutes(service.DurationInMinutes!.Value),
            Status = AppointmentStatus.Pending,
            TotalPrice = service.Price!.Value,
            CustomerNote = request.CustomerNote?.Trim()
        };

        _context.Appointments.Add(appointment);
        await _context.SaveChangesAsync();
        return appointment.Id;
    }

    private async Task<EmployeeServiceEntity> GetBookableServiceAsync(
        Guid tenantId,
        Guid employeeId,
        Guid serviceId) =>
        await _context.EmployeeServices
            .IgnoreQueryFilters()
            .AsNoTracking()
            .SingleOrDefaultAsync(service =>
                service.TenantId == tenantId &&
                service.EmployeeId == employeeId &&
                service.Id == serviceId &&
                service.IsActive &&
                service.ApprovalStatus == ServiceApprovalStatus.Approved)
        ?? throw new KeyNotFoundException("An active, approved service was not found.");
}

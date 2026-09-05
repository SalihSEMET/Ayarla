using Ayarla.Application.DTOs.Analytics;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public sealed class AnalyticsManager : IAnalyticsManager
{
    private readonly AppDbContext _context;

    public AnalyticsManager(AppDbContext context)
    {
        _context = context;
    }

    public async Task<DashboardStatsDto> GetGeneralStatsAsync(DateTime startDate, DateTime endDate)
    {
        EnsureTenantContext();
        var rangeEnd = endDate.Date.AddDays(1);
        var appointments = _context.Appointments
            .AsNoTracking()
            .Where(appointment => appointment.StartAtUtc >= startDate.Date && appointment.StartAtUtc < rangeEnd);

        return new DashboardStatsDto
        {
            TotalAppointments = await appointments.CountAsync(),
            CompletedAppointments = await appointments.CountAsync(appointment =>
                appointment.Status == AppointmentStatus.Completed),
            CanceledAppointments = await appointments.CountAsync(appointment =>
                appointment.Status == AppointmentStatus.Canceled),
            TotalRevenue = await appointments
                .Where(appointment =>
                    appointment.Status == AppointmentStatus.Approved ||
                    appointment.Status == AppointmentStatus.Completed)
                .SumAsync(appointment => (decimal?)appointment.TotalPrice) ?? 0
        };
    }

    public async Task<List<EmployeePerformanceDto>> GetEmployeePerformancesAsync(
        DateTime startDate,
        DateTime endDate)
    {
        EnsureTenantContext();
        var rangeEnd = endDate.Date.AddDays(1);

        return await _context.Appointments
            .AsNoTracking()
            .Where(appointment => appointment.StartAtUtc >= startDate.Date && appointment.StartAtUtc < rangeEnd)
            .GroupBy(appointment => new
            {
                appointment.EmployeeId,
                appointment.Employee.User.FirstName,
                appointment.Employee.User.LastName
            })
            .Select(group => new EmployeePerformanceDto
            {
                EmployeeName = group.Key.FirstName + " " + group.Key.LastName,
                AppointmentCount = group.Count(),
                RevenueGenerated = group
                    .Where(appointment =>
                        appointment.Status == AppointmentStatus.Approved ||
                        appointment.Status == AppointmentStatus.Completed)
                    .Sum(appointment => appointment.TotalPrice)
            })
            .OrderByDescending(item => item.RevenueGenerated)
            .ToListAsync();
    }

    private void EnsureTenantContext()
    {
        if (!_context.TenantId.HasValue)
        {
            throw new ForbiddenException("A tenant context is required for this operation.");
        }
    }
}

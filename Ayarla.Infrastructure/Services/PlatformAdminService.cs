using Ayarla.Application.DTOs.Admin;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public sealed class PlatformAdminService : IPlatformAdminService
{
    private readonly AppDbContext _context;

    public PlatformAdminService(AppDbContext context)
    {
        _context = context;
    }

    public async Task<PlatformSummaryDto> GetSummaryAsync()
    {
        var appointments = _context.Appointments
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(appointment => appointment.IsActive);
        return new PlatformSummaryDto
        {
            ActiveBusinesses = await _context.Businesses.CountAsync(),
            ActiveUsers = await _context.Users.CountAsync(),
            TotalAppointments = await appointments.CountAsync(),
            CompletedAppointments = await appointments.CountAsync(appointment =>
                appointment.Status == AppointmentStatus.Completed),
            PendingAppointments = await appointments.CountAsync(appointment =>
                appointment.Status == AppointmentStatus.Pending),
            FailedReminders = await _context.AppointmentReminders
                .IgnoreQueryFilters()
                .CountAsync(reminder =>
                    reminder.IsActive && reminder.Status == ReminderDeliveryStatus.Failed),
            CompletedTransactionVolume = await appointments
                .Where(appointment => appointment.Status == AppointmentStatus.Completed)
                .SumAsync(appointment => (decimal?)appointment.TotalPrice) ?? 0
        };
    }

    public async Task<IReadOnlyList<PlatformBusinessDto>> GetBusinessesAsync()
    {
        var businesses = await _context.Businesses
            .AsNoTracking()
            .OrderByDescending(business => business.CreatedAt)
            .Select(business => new PlatformBusinessDto
            {
                BusinessId = business.Id,
                VerificationStatus = business.VerificationStatus.ToString(),
                VerificationReason = business.VerificationReason,
                VerificationEvidence = business.VerificationEvidence,
                VerificationAppeal = business.VerificationAppeal,
                HasLocationProof = _context.ConsumedLocationProofs.Any(x => x.BusinessId == business.Id),
                OwnerEmailVerified = business.Owner.EmailVerifiedAtUtc != null,
                Address = business.Neighborhood + ", " + business.Street + ", " + business.AddressDetail,
                TenantId = business.TenantId,
                BusinessName = business.Name,
                Category = business.Category,
                City = business.City,
                District = business.District,
                OwnerEmail = business.Owner.Email,
                CreatedAtUtc = business.CreatedAt
            })
            .ToListAsync();
        var tenantIds = businesses.Select(business => business.TenantId).ToArray();
        var employeeCounts = await _context.Employees
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(employee => employee.IsActive && tenantIds.Contains(employee.TenantId))
            .GroupBy(employee => employee.TenantId)
            .Select(group => new { TenantId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.TenantId, item => item.Count);
        var appointmentStats = await _context.Appointments
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(appointment => appointment.IsActive && tenantIds.Contains(appointment.TenantId))
            .GroupBy(appointment => appointment.TenantId)
            .Select(group => new
            {
                TenantId = group.Key,
                Count = group.Count(),
                Revenue = group
                    .Where(appointment => appointment.Status == AppointmentStatus.Completed)
                    .Sum(appointment => appointment.TotalPrice)
            })
            .ToDictionaryAsync(item => item.TenantId);

        foreach (var business in businesses)
        {
            business.EmployeeCount = employeeCounts.GetValueOrDefault(business.TenantId);
            if (appointmentStats.TryGetValue(business.TenantId, out var stats))
            {
                business.AppointmentCount = stats.Count;
                business.CompletedRevenue = stats.Revenue;
            }
        }
        return businesses;
    }
}

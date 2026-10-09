using Ayarla.Application.DTOs.Admin;
using Ayarla.Application.DTOs.Common;
using Ayarla.Application.Exceptions;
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
        => (await GetBusinessesCoreAsync(null, null, CancellationToken.None)).Items;

    public Task<CursorPageDto<PlatformBusinessDto>> GetBusinessesPageAsync(CursorPageRequestDto request,
        string? search, CancellationToken cancellationToken = default)
        => GetBusinessesCoreAsync(request, search, cancellationToken);

    private async Task<CursorPageDto<PlatformBusinessDto>> GetBusinessesCoreAsync(CursorPageRequestDto? request,
        string? search, CancellationToken cancellationToken)
    {
        search = search?.Trim();
        if (search?.Length > 200) throw new RequestValidationException("Search cannot exceed 200 characters.");
        var scope = $"admin-businesses:{search}";
        var cursor = request is null ? null : KeysetPagination.Decode(request, scope);
        var query = _context.Businesses.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(b => EF.Functions.Collate(b.Name, "Turkish_100_CI_AI").Contains(search) ||
                EF.Functions.Collate(b.Category, "Turkish_100_CI_AI").Contains(search) ||
                EF.Functions.Collate(b.City, "Turkish_100_CI_AI").Contains(search) ||
                EF.Functions.Collate(b.District, "Turkish_100_CI_AI").Contains(search) ||
                EF.Functions.Collate(b.Owner.Email, "Turkish_100_CI_AI").Contains(search));
        if (request is not null) query = KeysetPagination.Seek(query, cursor, b => b.CreatedAt);
        var ordered = query
            .OrderByDescending(business => business.CreatedAt)
            .ThenByDescending(business => business.Id);
        var businesses = await (request is null ? ordered : ordered.Take(request.PageSize + 1))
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
            .ToListAsync(cancellationToken);
        var page = request is null ? new CursorPageDto<PlatformBusinessDto>(businesses, null) :
            KeysetPagination.Page(businesses, request, scope, b => b.CreatedAtUtc, b => b.BusinessId);
        businesses = page.Items.ToList();
        var tenantIds = businesses.Select(business => business.TenantId).ToArray();
        var employeeCounts = await _context.Employees
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(employee => employee.IsActive && tenantIds.Contains(employee.TenantId))
            .GroupBy(employee => employee.TenantId)
            .Select(group => new { TenantId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.TenantId, item => item.Count, cancellationToken);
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
            .ToDictionaryAsync(item => item.TenantId, cancellationToken);

        foreach (var business in businesses)
        {
            business.EmployeeCount = employeeCounts.GetValueOrDefault(business.TenantId);
            if (appointmentStats.TryGetValue(business.TenantId, out var stats))
            {
                business.AppointmentCount = stats.Count;
                business.CompletedRevenue = stats.Revenue;
            }
        }
        return new(businesses, page.NextCursor);
    }
}

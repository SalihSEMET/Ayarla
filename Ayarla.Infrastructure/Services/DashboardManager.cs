using Ayarla.Application.DTOs.Dashboard;
using Ayarla.Application.DTOs.Common;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public sealed class DashboardManager : IDashboardManager
{
    private readonly AppDbContext _context;
    private readonly TimeProvider _timeProvider;
    private readonly AppointmentLifecycleOptions _lifecycleOptions;
    private readonly AppointmentNoShowOptions _noShowOptions;

    public DashboardManager(
        AppDbContext context,
        TimeProvider timeProvider,
        AppointmentLifecycleOptions lifecycleOptions,
        AppointmentNoShowOptions noShowOptions)
    {
        _context = context;
        _timeProvider = timeProvider;
        _lifecycleOptions = lifecycleOptions;
        _noShowOptions = noShowOptions;
    }

    public async Task<List<TenantAppointmentDto>> GetAppointmentsAsync()
    {
        var tenantId = EnsureTenantContext();
        var timeZoneId = await _context.Businesses.Where(business => business.TenantId == tenantId)
            .Select(business => business.TimeZoneId).SingleAsync();

        var appointments = await _context.Appointments
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Include(appointment => appointment.Customer)
            .Include(appointment => appointment.Employee)
                .ThenInclude(employee => employee.User)
            .Include(appointment => appointment.EmployeeService)
            .Where(appointment =>
                appointment.TenantId == tenantId &&
                appointment.IsActive)
            .OrderByDescending(appointment => appointment.StartAtUtc)
            .ToListAsync();

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        return appointments
            .Select(appointment => AppointmentLifecyclePolicy.ToStaffDto(
                appointment,
                nowUtc,
                _lifecycleOptions,
                _noShowOptions,
                timeZoneId))
            .ToList();
    }

    public async Task<CursorPageDto<TenantAppointmentDto>> GetAppointmentsPageAsync(
        CursorPageRequestDto request, CancellationToken cancellationToken = default)
    {
        var tenantId = EnsureTenantContext();
        var scope = $"dashboard:{tenantId}";
        var cursor = KeysetPagination.Decode(request, scope);
        var zone = await _context.Businesses.Where(b => b.TenantId == tenantId)
            .Select(b => b.TimeZoneId).SingleAsync(cancellationToken);
        var query = _context.Appointments.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.IsActive);
        var rows = await KeysetPagination.Seek(query, cursor, a => a.StartAtUtc)
            .OrderByDescending(a => a.StartAtUtc).ThenByDescending(a => a.Id)
            .Take(request.PageSize + 1)
            .Include(a => a.Customer).Include(a => a.Employee).ThenInclude(e => e.User)
            .Include(a => a.EmployeeService).ToListAsync(cancellationToken);
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var page = KeysetPagination.Page(rows, request, scope, a => a.StartAtUtc, a => a.Id);
        return new(page.Items.Select(a => AppointmentLifecyclePolicy.ToStaffDto(
            a, now, _lifecycleOptions, _noShowOptions, zone)).ToArray(), page.NextCursor);
    }

    private Guid EnsureTenantContext()
    {
        return _context.TenantId ?? throw new ForbiddenException(
            "A tenant context is required for this operation.");
    }
}

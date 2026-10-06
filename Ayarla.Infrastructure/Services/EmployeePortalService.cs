using Ayarla.Application.DTOs.Dashboard;
using Ayarla.Application.DTOs.Employee;
using Ayarla.Application.DTOs.EmployeeService;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public sealed class EmployeePortalService : IEmployeePortalService
{
    private readonly AppDbContext _context;
    private readonly AppointmentLifecycleOptions _lifecycleOptions;
    private readonly AppointmentNoShowOptions _noShowOptions;
    private readonly TimeProvider _timeProvider;

    public EmployeePortalService(
        AppDbContext context,
        AppointmentLifecycleOptions lifecycleOptions,
        AppointmentNoShowOptions noShowOptions,
        TimeProvider timeProvider)
    {
        _context = context;
        _lifecycleOptions = lifecycleOptions;
        _noShowOptions = noShowOptions;
        _timeProvider = timeProvider;
    }

    public async Task<EmployeeDto> GetProfileAsync(Guid userId)
    {
        var employee = await GetEmployeeQuery(userId)
            .Select(item => new EmployeeDto
            {
                Id = item.Id,
                UserId = item.UserId,
                TimeZoneId = _context.Businesses.Where(business => business.TenantId == item.TenantId)
                    .Select(business => business.TimeZoneId).First(),
                FirstName = item.User.FirstName,
                LastName = item.User.LastName,
                Title = item.Title,
                Email = item.User.Email,
                IsActive = item.IsActive,
                CreatedAt = item.CreatedAt
            })
            .SingleOrDefaultAsync();
        return employee ?? throw new ForbiddenException(
            "An active employee profile is required.");
    }

    public async Task<IReadOnlyList<TenantAppointmentDto>> GetAppointmentsAsync(
        Guid userId,
        DateOnly? localDate)
    {
        var tenantId = EnsureTenantContext();
        var timeZoneId = await _context.Businesses.Where(business => business.TenantId == tenantId)
            .Select(business => business.TimeZoneId).SingleAsync();
        var employeeId = await GetRequiredEmployeeIdAsync(userId);
        var query = _context.Appointments
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Include(appointment => appointment.Customer)
            .Include(appointment => appointment.Employee)
                .ThenInclude(employee => employee.User)
            .Include(appointment => appointment.EmployeeService)
            .Where(appointment =>
                appointment.TenantId == tenantId &&
                appointment.EmployeeId == employeeId &&
                appointment.IsActive);
        if (localDate.HasValue)
        {
            var (startUtc, endUtc) = await GetUtcDateRangeAsync(localDate.Value);
            query = query.Where(appointment =>
                appointment.StartAtUtc < endUtc &&
                appointment.EndAtUtc > startUtc);
        }

        var appointments = await query
            .OrderBy(appointment => appointment.StartAtUtc)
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

    public async Task<IReadOnlyList<EmployeeServiceDto>> GetServicesAsync(Guid userId)
    {
        var employeeId = await GetRequiredEmployeeIdAsync(userId);
        return await _context.EmployeeServices
            .AsNoTracking()
            .Where(service => service.EmployeeId == employeeId)
            .OrderBy(service => service.ServiceName)
            .Select(service => new EmployeeServiceDto
            {
                Id = service.Id,
                EmployeeId = service.EmployeeId,
                ServiceName = service.ServiceName,
                ProposedDurationInMinutes = service.ProposedDurationInMinutes,
                ProposedBufferInMinutes = service.ProposedBufferInMinutes,
                DurationInMinutes = service.DurationInMinutes,
                BufferInMinutes = service.BufferInMinutes,
                Price = service.Price,
                ApprovalStatus = service.ApprovalStatus,
                RejectionReason = service.RejectionReason,
                IsActive = service.IsActive
            })
            .ToListAsync();
    }

    private IQueryable<Ayarla.Domain.Entities.Tenant.Employee> GetEmployeeQuery(Guid userId)
    {
        if (userId == Guid.Empty)
        {
            throw new RequestValidationException("User ID is required.");
        }
        EnsureTenantContext();
        return _context.Employees
            .AsNoTracking()
            .Where(employee => employee.UserId == userId);
    }

    private async Task<Guid> GetRequiredEmployeeIdAsync(Guid userId)
    {
        var employeeId = await GetEmployeeQuery(userId)
            .Select(employee => employee.Id)
            .SingleOrDefaultAsync();
        return employeeId == Guid.Empty
            ? throw new ForbiddenException("An active employee profile is required.")
            : employeeId;
    }

    private async Task<(DateTime StartUtc, DateTime EndUtc)> GetUtcDateRangeAsync(
        DateOnly localDate)
    {
        var tenantId = EnsureTenantContext();
        var timeZoneId = await _context.Businesses
            .Where(business => business.TenantId == tenantId)
            .Select(business => business.TimeZoneId)
            .SingleAsync();
        TimeZoneInfo timeZone;
        try
        {
            timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (Exception exception) when (
            exception is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            throw new InvalidOperationException("The business time zone is invalid.", exception);
        }

        var localStart = DateTime.SpecifyKind(
            localDate.ToDateTime(TimeOnly.MinValue),
            DateTimeKind.Unspecified);
        var localEnd = DateTime.SpecifyKind(
            localDate.AddDays(1).ToDateTime(TimeOnly.MinValue),
            DateTimeKind.Unspecified);
        return (
            TimeZoneInfo.ConvertTimeToUtc(localStart, timeZone),
            TimeZoneInfo.ConvertTimeToUtc(localEnd, timeZone));
    }

    private Guid EnsureTenantContext() =>
        _context.TenantId ?? throw new ForbiddenException(
            "A tenant context is required for employee operations.");
}

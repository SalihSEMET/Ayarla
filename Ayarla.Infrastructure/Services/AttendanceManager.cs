using System.Data;
using Ayarla.Application.DTOs.Attendance;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Application.Models.Attendance;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public sealed class AttendanceManager : IAttendanceManager
{
    private readonly AppDbContext _context;
    private readonly IAttendanceQrTokenProvider _tokenProvider;
    private readonly TimeProvider _timeProvider;

    public AttendanceManager(
        AppDbContext context,
        IAttendanceQrTokenProvider tokenProvider,
        TimeProvider timeProvider)
    {
        _context = context;
        _tokenProvider = tokenProvider;
        _timeProvider = timeProvider;
    }

    public async Task<AttendanceQrCodeDto> GetCurrentQrCodeAsync()
    {
        var tenantId = GetRequiredTenantId();
        var businessId = await _context.Businesses
            .Where(business => business.TenantId == tenantId)
            .Select(business => business.Id)
            .SingleAsync();
        return ToDto(_tokenProvider.Issue(businessId));
    }

    public async Task<AttendanceScanResultDto> ScanAsync(Guid userId, string token)
    {
        if (userId == Guid.Empty)
        {
            throw new RequestValidationException("User ID is required.");
        }

        var tenantId = GetRequiredTenantId();
        var qr = ValidateToken(token);
        var belongsToTenant = await _context.Businesses
            .AnyAsync(business => business.Id == qr.BusinessId && business.TenantId == tenantId);
        if (!belongsToTenant)
        {
            throw new ForbiddenException("The QR code belongs to another business.");
        }

        var employeeId = await _context.Employees
            .Where(employee => employee.UserId == userId)
            .Select(employee => employee.Id)
            .SingleOrDefaultAsync();
        if (employeeId == Guid.Empty)
        {
            throw new ForbiddenException("An active employee membership is required.");
        }

        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted);
        var lockedEmployees = await _context.Employees
            .Where(employee => employee.Id == employeeId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(
                employee => employee.AttendanceRevision,
                employee => employee.AttendanceRevision + 1));
        if (lockedEmployees != 1)
        {
            throw new ForbiddenException("An active employee membership is required.");
        }

        var alreadyRedeemed = await _context.AttendanceScans
            .AnyAsync(scan => scan.EmployeeId == employeeId && scan.TokenId == qr.TokenId);
        if (alreadyRedeemed)
        {
            throw new ConflictException("This QR code was already used by the employee.");
        }

        var scannedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var shift = await _context.AttendanceShifts
            .SingleOrDefaultAsync(item => item.EmployeeId == employeeId && item.CheckedOutAtUtc == null);
        AttendanceAction action;
        if (shift is null)
        {
            shift = AttendanceShift.Start(tenantId, employeeId, scannedAtUtc);
            _context.AttendanceShifts.Add(shift);
            action = AttendanceAction.CheckIn;
        }
        else
        {
            try
            {
                shift.CheckOut(scannedAtUtc);
            }
            catch (InvalidOperationException exception)
            {
                throw new ConflictException(exception.Message, exception);
            }
            catch (ArgumentException exception)
            {
                throw new InvalidOperationException(
                    "Attendance shift timeline is invalid.",
                    exception);
            }
            action = AttendanceAction.CheckOut;
        }

        _context.AttendanceScans.Add(AttendanceScan.Record(
            tenantId,
            shift.Id,
            employeeId,
            qr.TokenId,
            action,
            scannedAtUtc));
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();

        return new AttendanceScanResultDto
        {
            ShiftId = shift.Id,
            TimeZoneId = await _context.Businesses.Where(business => business.TenantId == tenantId)
                .Select(business => business.TimeZoneId).SingleAsync(),
            Action = action,
            CheckedInAtUtc = new DateTimeOffset(shift.CheckedInAtUtc),
            CheckedOutAtUtc = shift.CheckedOutAtUtc.HasValue
                ? new DateTimeOffset(shift.CheckedOutAtUtc.Value)
                : null
        };
    }

    public async Task<IReadOnlyList<AttendanceShiftDto>> GetMyShiftsAsync(
        Guid userId,
        DateOnly? localDate)
    {
        if (userId == Guid.Empty)
        {
            throw new RequestValidationException("User ID is required.");
        }

        var employeeId = await _context.Employees
            .Where(employee => employee.UserId == userId)
            .Select(employee => employee.Id)
            .SingleOrDefaultAsync();
        if (employeeId == Guid.Empty)
        {
            throw new ForbiddenException("An active employee membership is required.");
        }

        return await QueryShiftsAsync(employeeId, localDate);
    }

    public Task<IReadOnlyList<AttendanceShiftDto>> GetTenantShiftsAsync(DateOnly? localDate) =>
        QueryShiftsAsync(employeeId: null, localDate);

    private async Task<IReadOnlyList<AttendanceShiftDto>> QueryShiftsAsync(
        Guid? employeeId,
        DateOnly? localDate)
    {
        var tenantId = GetRequiredTenantId();
        var query = _context.AttendanceShifts
            .AsNoTracking()
            .Where(shift => shift.TenantId == tenantId);
        if (employeeId.HasValue)
        {
            query = query.Where(shift => shift.EmployeeId == employeeId.Value);
        }

        if (localDate.HasValue)
        {
            var (startUtc, endUtc) = await GetUtcDateRangeAsync(tenantId, localDate.Value);
            query = query.Where(shift =>
                shift.CheckedInAtUtc < endUtc &&
                (!shift.CheckedOutAtUtc.HasValue || shift.CheckedOutAtUtc.Value >= startUtc));
        }

        var timeZoneId = await _context.Businesses.Where(business => business.TenantId == tenantId)
            .Select(business => business.TimeZoneId).SingleAsync();
        var shifts = await query
            .OrderByDescending(shift => shift.CheckedInAtUtc)
            .Select(shift => new
            {
                ShiftId = shift.Id,
                shift.EmployeeId,
                EmployeeName = shift.Employee.User.FirstName + " " + shift.Employee.User.LastName,
                shift.CheckedInAtUtc,
                shift.CheckedOutAtUtc
            })
            .ToListAsync();
        return shifts
            .Select(shift => new AttendanceShiftDto
            {
                ShiftId = shift.ShiftId,
                TimeZoneId = timeZoneId,
                EmployeeId = shift.EmployeeId,
                EmployeeName = shift.EmployeeName,
                CheckedInAtUtc = new DateTimeOffset(shift.CheckedInAtUtc),
                CheckedOutAtUtc = shift.CheckedOutAtUtc.HasValue
                    ? new DateTimeOffset(shift.CheckedOutAtUtc.Value)
                    : null,
                IsOpen = shift.CheckedOutAtUtc is null
            })
            .ToList();
    }

    private async Task<(DateTime StartUtc, DateTime EndUtc)> GetUtcDateRangeAsync(
        Guid tenantId,
        DateOnly localDate)
    {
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

        var localStart = DateTime.SpecifyKind(localDate.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);
        var localEnd = DateTime.SpecifyKind(
            localDate.AddDays(1).ToDateTime(TimeOnly.MinValue),
            DateTimeKind.Unspecified);
        return (
            TimeZoneInfo.ConvertTimeToUtc(localStart, timeZone),
            TimeZoneInfo.ConvertTimeToUtc(localEnd, timeZone));
    }

    private Guid GetRequiredTenantId() =>
        _context.TenantId ?? throw new ForbiddenException(
            "A tenant context is required for attendance operations.");

    private AttendanceQrTokenResult ValidateToken(string token)
    {
        try
        {
            return _tokenProvider.Validate(token);
        }
        catch (InvalidOperationException exception)
        {
            throw new RequestValidationException(exception.Message);
        }
    }

    private AttendanceQrCodeDto ToDto(AttendanceQrTokenResult token) => new()
    {
        Token = token.Token,
        ExpiresAtUtc = token.ExpiresAtUtc,
        RefreshAfterSeconds = _tokenProvider.RefreshIntervalSeconds
    };
}

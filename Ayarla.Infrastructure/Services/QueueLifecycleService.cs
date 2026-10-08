using System.Data;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public sealed class QueueLifecycleService : IQueueLifecycleService
{
    private readonly AppDbContext _context;
    private readonly TimeProvider _timeProvider;
    private readonly QueueLifecycleOptions _options;

    public QueueLifecycleService(
        AppDbContext context,
        TimeProvider timeProvider,
        QueueLifecycleOptions options)
    {
        _context = context;
        _timeProvider = timeProvider;
        _options = options;
    }

    public async Task<int> ReconcileAsync(CancellationToken cancellationToken = default)
    {
        // Visit every employee, including queues whose opening hours or
        // dated schedules changed. Taking only the first batch could starve later queues.
        var employees = await _context.QueueEntries
            .IgnoreQueryFilters().AsNoTracking()
            .Where(entry => entry.IsActive &&
                (entry.Status == QueueEntryStatus.Waiting || entry.Status == QueueEntryStatus.Called))
            .Select(entry => new { entry.TenantId, entry.EmployeeId })
            .Distinct()
            .OrderBy(entry => entry.TenantId).ThenBy(entry => entry.EmployeeId)
            .ToListAsync(cancellationToken);
        var processed = 0;
        foreach (var batch in employees.Chunk(_options.BatchSize))
        {
            foreach (var employee in batch)
            {
                cancellationToken.ThrowIfCancellationRequested();
                processed += await ReconcileEmployeeAsync(
                    employee.TenantId, employee.EmployeeId, cancellationToken);
            }
        }

        return processed;
    }

    internal async Task<int> ReconcileEmployeeAsync(
        Guid tenantId,
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted, cancellationToken);
        await AcquireLocksAsync(_context, tenantId, employeeId, cancellationToken);
        var processed = await ReconcileEmployeeUnderLockAsync(tenantId, employeeId, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return processed;
    }

    internal async Task<int> ReconcileEmployeeUnderLockAsync(
        Guid tenantId,
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var entries = await _context.QueueEntries.IgnoreQueryFilters()
            .Where(entry => entry.TenantId == tenantId && entry.EmployeeId == employeeId &&
                entry.IsActive &&
                (entry.Status == QueueEntryStatus.Waiting || entry.Status == QueueEntryStatus.Called))
            .ToListAsync(cancellationToken);
        if (entries.Count == 0)
        {
            return 0;
        }

        var business = await _context.Businesses.IgnoreQueryFilters().AsNoTracking()
            .Include(item => item.Tenant).Include(item => item.OpeningHours)
            .SingleAsync(item => item.TenantId == tenantId, cancellationToken);
        var services = await _context.EmployeeServices.IgnoreQueryFilters().AsNoTracking()
            .Include(item => item.Employee)
            .Where(item => item.TenantId == tenantId && item.EmployeeId == employeeId)
            .ToDictionaryAsync(item => item.Id, cancellationToken);
        var policies = await _context.EmployeeQueuePolicies.IgnoreQueryFilters().AsNoTracking()
            .Where(item => item.TenantId == tenantId && item.EmployeeId == employeeId)
            .ToDictionaryAsync(item => item.Id, cancellationToken);
        var queueDates = entries.Select(entry => entry.QueueDate).Distinct().ToArray();
        var schedules = await _context.EmployeeSchedules.IgnoreQueryFilters().AsNoTracking()
            .Where(item => item.TenantId == tenantId && item.EmployeeId == employeeId && item.IsActive &&
                queueDates.Contains(item.WorkDate))
            .ToListAsync(cancellationToken);
        var exceptions = await _context.AvailabilityExceptions.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.IsActive && x.TenantId == tenantId && (x.EmployeeId == null || x.EmployeeId == employeeId))
            .ToListAsync(cancellationToken);
        var processed = 0;
        foreach (var entry in entries)
        {
            // A scoped manager may already have tracked an entry before the lock.
            await _context.Entry(entry).ReloadAsync(cancellationToken);
            if (!entry.IsActive ||
                entry.Status is not (QueueEntryStatus.Waiting or QueueEntryStatus.Called))
            {
                continue;
            }

            policies.TryGetValue(entry.EmployeeQueuePolicyId, out var policy);
            var service = services[entry.EmployeeServiceId];
            var joinedWindow = QueueWindowResolver.Resolve(
                business, service, policy, schedules, AsUtc(entry.JoinedAtUtc), exceptions);
            if (!entry.WindowEndsAtUtc.HasValue && joinedWindow.IsOpen &&
                joinedWindow.EndsAtUtc > entry.JoinedAtUtc &&
                (!entry.CalledAtUtc.HasValue || joinedWindow.EndsAtUtc > entry.CalledAtUtc))
            {
                entry.InitializeWindow(joinedWindow.EndsAtUtc!.Value);
            }

            // Resolve the original window against today's configuration as well as
            // its immutable admission deadline. A shortened shift cannot extend it.
            var unavailable = !joinedWindow.IsOpen || joinedWindow.LocalDate != entry.QueueDate ||
                joinedWindow.Period != entry.Period;
            var effectiveEnd = entry.WindowEndsAtUtc;
            if (joinedWindow.EndsAtUtc.HasValue &&
                (!effectiveEnd.HasValue || joinedWindow.EndsAtUtc < effectiveEnd))
            {
                effectiveEnd = joinedWindow.EndsAtUtc;
            }

            if (unavailable || !effectiveEnd.HasValue || now >= effectiveEnd.Value)
            {
                entry.Expire(now, windowClosed: unavailable || effectiveEnd < entry.WindowEndsAtUtc);
                processed++;
            }
            else if (entry.Status == QueueEntryStatus.Called &&
                (entry.CalledExpiresAtUtc ?? entry.CalledAtUtc!.Value.AddMinutes(
                    _options.CalledTimeoutMinutes)) <= now)
            {
                entry.MarkNoShow(now);
                processed++;
            }
        }

        return processed;
    }

    // The lock order matches bookings and policy mutations. Inactive rows must
    // still be locked so old Waiting/Called entries can expire after deactivation.
    internal static async Task AcquireLocksAsync(
        AppDbContext context,
        Guid tenantId,
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        var businesses = await context.Businesses.IgnoreQueryFilters()
            .Where(item => item.TenantId == tenantId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(
                item => item.ReviewCount, item => item.ReviewCount), cancellationToken);
        if (businesses != 1)
        {
            throw new ResourceNotFoundException("Business not found.");
        }

        var employees = await context.Employees.IgnoreQueryFilters()
            .Where(item => item.TenantId == tenantId && item.Id == employeeId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(
                item => item.BookingRevision, item => item.BookingRevision + 1), cancellationToken);
        if (employees != 1)
        {
            throw new ResourceNotFoundException("Employee not found.");
        }
    }

    private static DateTime AsUtc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);
}

using System.Data;
using Ayarla.Application.DTOs.Queue;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using EmployeeServiceEntity = Ayarla.Domain.Entities.Tenant.EmployeeService;

namespace Ayarla.Infrastructure.Services;

public sealed class QueueManager : IQueueManager
{
    private static readonly QueueEntryStatus[] CapacityConsumingStatuses =
    [
        QueueEntryStatus.Waiting,
        QueueEntryStatus.Called,
        QueueEntryStatus.Serving,
        QueueEntryStatus.Completed
    ];

    private static readonly QueueEntryStatus[] ActiveFlowStatuses =
    [
        QueueEntryStatus.Waiting,
        QueueEntryStatus.Called,
        QueueEntryStatus.Serving
    ];

    private readonly AppDbContext _context;
    private readonly TimeProvider _timeProvider;

    public QueueManager(AppDbContext context, TimeProvider timeProvider)
    {
        _context = context;
        _timeProvider = timeProvider;
    }

    public async Task<QueuePolicyDto?> GetPolicyAsync(
        Guid userId,
        Guid employeeServiceId,
        bool isOwner)
    {
        await EnsureStaffCanManageServiceAsync(userId, employeeServiceId, isOwner);
        var policy = await _context.EmployeeQueuePolicies
            .AsNoTracking()
            .Include(item => item.Employee)
            .ThenInclude(employee => employee.User)
            .Include(item => item.EmployeeService)
            .Where(item => item.EmployeeServiceId == employeeServiceId)
            .SingleOrDefaultAsync();
        return policy is null ? null : ToPolicyDto(policy);
    }

    public async Task<QueuePolicyDto> ConfigurePolicyAsync(
        Guid userId,
        UpsertQueuePolicyDto request,
        bool isOwner)
    {
        var service = await EnsureStaffCanManageServiceAsync(
            userId,
            request.EmployeeServiceId,
            isOwner);
        var policy = await _context.EmployeeQueuePolicies
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(item =>
                item.TenantId == service.TenantId &&
                item.EmployeeServiceId == request.EmployeeServiceId);
        if (policy is null)
        {
            policy = EmployeeQueuePolicy.CreateDaily(
                service.TenantId,
                service.EmployeeId,
                service.Id,
                request.DailyQuota ?? request.MorningQuota ?? 1);
            _context.EmployeeQueuePolicies.Add(policy);
        }
        else
        {
            policy.IsActive = true;
        }

        switch (request.CapacityMode)
        {
            case QueueCapacityMode.Daily:
                policy.ConfigureDaily(request.DailyQuota
                    ?? throw new ArgumentException("Daily quota is required."));
                break;
            case QueueCapacityMode.SplitDay:
                policy.ConfigureSplitDay(
                    request.MorningQuota
                        ?? throw new ArgumentException("Morning quota is required."),
                    request.AfternoonQuota
                        ?? throw new ArgumentException("Afternoon quota is required."),
                    request.AfternoonStartsAt
                        ?? throw new ArgumentException("Afternoon start time is required."));
                break;
            default:
                throw new ArgumentOutOfRangeException(
                    nameof(request.CapacityMode),
                    "Unsupported queue capacity mode.");
        }

        await _context.SaveChangesAsync();
        var savedPolicy = await _context.EmployeeQueuePolicies
            .AsNoTracking()
            .Include(item => item.Employee)
            .ThenInclude(employee => employee.User)
            .Include(item => item.EmployeeService)
            .Where(item => item.Id == policy.Id)
            .SingleAsync();
        return ToPolicyDto(savedPolicy);
    }

    public async Task DisablePolicyAsync(Guid userId, Guid employeeServiceId, bool isOwner)
    {
        var service = await EnsureStaffCanManageServiceAsync(userId, employeeServiceId, isOwner);
        var policy = await _context.EmployeeQueuePolicies
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(item =>
                item.TenantId == service.TenantId &&
                item.EmployeeServiceId == employeeServiceId &&
                item.IsActive);
        if (policy is null)
        {
            return;
        }

        policy.IsActive = false;
        policy.UpdatedAt = _timeProvider.GetUtcNow().UtcDateTime;
        await _context.SaveChangesAsync();
    }

    public async Task<QueueAvailabilityDto> GetAvailabilityAsync(
        Guid businessId,
        Guid employeeServiceId)
    {
        var reference = await GetQueueReferenceAsync(businessId, employeeServiceId);
        var localNow = GetLocalNow(reference.TimeZoneId);
        if (reference.Policy is null)
        {
            return new QueueAvailabilityDto
            {
                BusinessId = businessId,
                EmployeeServiceId = employeeServiceId,
                IsEnabled = false,
                LocalDate = DateOnly.FromDateTime(localNow)
            };
        }

        var period = reference.Policy.ResolvePeriod(TimeOnly.FromDateTime(localNow));
        var localDate = DateOnly.FromDateTime(localNow);
        var admittedCount = await CountAdmittedAsync(
            reference.TenantId,
            employeeServiceId,
            localDate,
            period);
        var waitingCount = await CountWaitingAsync(
            reference.TenantId,
            employeeServiceId,
            localDate,
            period);
        var capacity = reference.Policy.GetQuota(period);
        return new QueueAvailabilityDto
        {
            BusinessId = businessId,
            EmployeeServiceId = employeeServiceId,
            IsEnabled = true,
            LocalDate = localDate,
            Period = period,
            Capacity = capacity,
            AdmittedCount = admittedCount,
            RemainingCapacity = Math.Max(0, capacity - admittedCount),
            EstimatedWaitMinutes = waitingCount * reference.DurationInMinutes
        };
    }

    public async Task<QueueEntryDto> JoinAsync(Guid customerId, JoinQueueDto request)
    {
        if (customerId == Guid.Empty)
        {
            throw new ArgumentException("Customer ID is required.", nameof(customerId));
        }

        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted);
        var reference = await GetQueueReferenceAsync(request.BusinessId, request.EmployeeServiceId);
        if (reference.Policy is null)
        {
            throw new InvalidOperationException("Queue is not enabled for this service.");
        }

        var lockedEmployees = await _context.Employees
            .IgnoreQueryFilters()
            .Where(employee =>
                employee.TenantId == reference.TenantId &&
                employee.Id == reference.EmployeeId &&
                employee.IsActive)
            .ExecuteUpdateAsync(setters => setters.SetProperty(
                employee => employee.BookingRevision,
                employee => employee.BookingRevision + 1));
        if (lockedEmployees != 1)
        {
            throw new KeyNotFoundException("Active employee not found.");
        }

        var localNow = GetLocalNow(reference.TimeZoneId);
        var localDate = DateOnly.FromDateTime(localNow);
        var period = reference.Policy.ResolvePeriod(TimeOnly.FromDateTime(localNow));
        if (await _context.QueueEntries
            .IgnoreQueryFilters()
            .AnyAsync(entry =>
                entry.TenantId == reference.TenantId &&
                entry.EmployeeServiceId == request.EmployeeServiceId &&
                entry.QueueDate == localDate &&
                entry.CustomerId == customerId &&
                ActiveFlowStatuses.Contains(entry.Status) &&
                entry.IsActive))
        {
            throw new InvalidOperationException("You already have an active place in this queue.");
        }

        var admittedCount = await CountAdmittedAsync(
            reference.TenantId,
            request.EmployeeServiceId,
            localDate,
            period);
        if (admittedCount >= reference.Policy.GetQuota(period))
        {
            throw new InvalidOperationException("The queue quota for this period is full.");
        }

        var lastNumber = await _context.QueueEntries
            .IgnoreQueryFilters()
            .Where(entry =>
                entry.TenantId == reference.TenantId &&
                entry.EmployeeServiceId == request.EmployeeServiceId &&
                entry.QueueDate == localDate)
            .MaxAsync(entry => (int?)entry.QueueNumber) ?? 0;
        var entry = QueueEntry.Create(
            reference.TenantId,
            reference.Policy.Id,
            reference.EmployeeId,
            request.EmployeeServiceId,
            customerId,
            localDate,
            period,
            lastNumber + 1,
            _timeProvider.GetUtcNow().UtcDateTime);
        _context.QueueEntries.Add(entry);
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();

        return await GetEntryDtoAsync(entry.Id, customerId);
    }

    public async Task<IReadOnlyList<QueueEntryDto>> GetCustomerEntriesAsync(Guid customerId)
    {
        if (customerId == Guid.Empty)
        {
            throw new ArgumentException("Customer ID is required.", nameof(customerId));
        }

        var entries = await QueryEntries(customerId)
            .OrderByDescending(item => item.QueueDate)
            .ThenByDescending(item => item.QueueNumber)
            .ToListAsync();
        await PopulatePositionsAsync(entries);
        return entries;
    }

    public async Task CancelAsync(Guid customerId, Guid queueEntryId)
    {
        var entry = await _context.QueueEntries
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(item =>
                item.Id == queueEntryId &&
                item.CustomerId == customerId &&
                item.IsActive)
            ?? throw new KeyNotFoundException("Queue entry not found.");
        entry.Cancel(_timeProvider.GetUtcNow().UtcDateTime);
        await _context.SaveChangesAsync();
    }

    private async Task<EmployeeServiceEntity> EnsureStaffCanManageServiceAsync(
        Guid userId,
        Guid employeeServiceId,
        bool isOwner)
    {
        var tenantId = _context.TenantId
            ?? throw new UnauthorizedAccessException("A tenant context is required.");
        var service = await _context.EmployeeServices
            .Include(item => item.Employee)
            .SingleOrDefaultAsync(item => item.Id == employeeServiceId)
            ?? throw new KeyNotFoundException("Service not found.");
        if (service.TenantId != tenantId ||
            (!isOwner && service.Employee.UserId != userId))
        {
            throw new UnauthorizedAccessException("You cannot manage this queue.");
        }

        if (service.ApprovalStatus != ServiceApprovalStatus.Approved)
        {
            throw new InvalidOperationException("Only an approved service can use a queue.");
        }

        return service;
    }

    private async Task<QueueReference> GetQueueReferenceAsync(
        Guid businessId,
        Guid employeeServiceId)
    {
        var business = await _context.Businesses
            .AsNoTracking()
            .Where(item => item.Id == businessId)
            .Select(item => new { item.TenantId, item.TimeZoneId })
            .SingleOrDefaultAsync()
            ?? throw new KeyNotFoundException("Business not found.");
        var service = await _context.EmployeeServices
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(item =>
                item.Id == employeeServiceId &&
                item.TenantId == business.TenantId &&
                item.IsActive &&
                item.ApprovalStatus == ServiceApprovalStatus.Approved)
            .Select(item => new
            {
                item.EmployeeId,
                DurationInMinutes = item.DurationInMinutes!.Value
            })
            .SingleOrDefaultAsync()
            ?? throw new KeyNotFoundException("Approved service not found for this business.");
        var policy = await _context.EmployeeQueuePolicies
            .IgnoreQueryFilters()
            .AsNoTracking()
            .SingleOrDefaultAsync(item =>
                item.TenantId == business.TenantId &&
                item.EmployeeServiceId == employeeServiceId &&
                item.IsActive);
        return new QueueReference(
            business.TenantId,
            business.TimeZoneId,
            service.EmployeeId,
            service.DurationInMinutes,
            policy);
    }

    private Task<int> CountAdmittedAsync(
        Guid tenantId,
        Guid serviceId,
        DateOnly date,
        QueuePeriod period) =>
        _context.QueueEntries
            .IgnoreQueryFilters()
            .CountAsync(entry =>
                entry.TenantId == tenantId &&
                entry.EmployeeServiceId == serviceId &&
                entry.QueueDate == date &&
                entry.Period == period &&
                CapacityConsumingStatuses.Contains(entry.Status) &&
                entry.IsActive);

    private Task<int> CountWaitingAsync(
        Guid tenantId,
        Guid serviceId,
        DateOnly date,
        QueuePeriod period) =>
        _context.QueueEntries
            .IgnoreQueryFilters()
            .CountAsync(entry =>
                entry.TenantId == tenantId &&
                entry.EmployeeServiceId == serviceId &&
                entry.QueueDate == date &&
                entry.Period == period &&
                ActiveFlowStatuses.Contains(entry.Status) &&
                entry.IsActive);

    private IQueryable<QueueEntryDto> QueryEntries(Guid customerId) =>
        from entry in _context.QueueEntries.IgnoreQueryFilters().AsNoTracking()
        join business in _context.Businesses.AsNoTracking()
            on entry.TenantId equals business.TenantId
        where entry.CustomerId == customerId && entry.IsActive
        select new QueueEntryDto
        {
            Id = entry.Id,
            BusinessId = business.Id,
            BusinessName = business.Name,
            EmployeeId = entry.EmployeeId,
            EmployeeName = entry.Employee.User.FirstName + " " + entry.Employee.User.LastName,
            EmployeeServiceId = entry.EmployeeServiceId,
            ServiceName = entry.EmployeeService.ServiceName,
            QueueDate = entry.QueueDate,
            Period = entry.Period,
            QueueNumber = entry.QueueNumber,
            Status = entry.Status,
            JoinedAtUtc = new DateTimeOffset(entry.JoinedAtUtc),
            CanCancel = entry.Status == QueueEntryStatus.Waiting
        };

    private async Task<QueueEntryDto> GetEntryDtoAsync(Guid entryId, Guid customerId)
    {
        var item = await QueryEntries(customerId)
            .SingleAsync(entry => entry.Id == entryId);
        await PopulatePositionsAsync([item]);
        return item;
    }

    private async Task PopulatePositionsAsync(IReadOnlyCollection<QueueEntryDto> entries)
    {
        foreach (var entry in entries.Where(item => ActiveFlowStatuses.Contains(item.Status)))
        {
            entry.PeopleAhead = await _context.QueueEntries
                .IgnoreQueryFilters()
                .CountAsync(item =>
                    item.EmployeeServiceId == entry.EmployeeServiceId &&
                    item.QueueDate == entry.QueueDate &&
                    item.Period == entry.Period &&
                    item.QueueNumber < entry.QueueNumber &&
                    ActiveFlowStatuses.Contains(item.Status) &&
                    item.IsActive);
            var duration = await _context.EmployeeServices
                .IgnoreQueryFilters()
                .Where(item => item.Id == entry.EmployeeServiceId)
                .Select(item => item.DurationInMinutes!.Value)
                .SingleAsync();
            entry.EstimatedWaitMinutes = entry.PeopleAhead * duration;
        }
    }

    private DateTime GetLocalNow(string timeZoneId)
    {
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        return TimeZoneInfo.ConvertTimeFromUtc(_timeProvider.GetUtcNow().UtcDateTime, timeZone);
    }

    private static QueuePolicyDto ToPolicyDto(EmployeeQueuePolicy policy) => new()
    {
        Id = policy.Id,
        EmployeeId = policy.EmployeeId,
        EmployeeServiceId = policy.EmployeeServiceId,
        EmployeeName = policy.Employee.User.FirstName + " " + policy.Employee.User.LastName,
        ServiceName = policy.EmployeeService.ServiceName,
        CapacityMode = policy.CapacityMode,
        DailyQuota = policy.DailyQuota,
        MorningQuota = policy.MorningQuota,
        AfternoonQuota = policy.AfternoonQuota,
        AfternoonStartsAt = policy.AfternoonStartsAt
    };

    private sealed record QueueReference(
        Guid TenantId,
        string TimeZoneId,
        Guid EmployeeId,
        int DurationInMinutes,
        EmployeeQueuePolicy? Policy);
}

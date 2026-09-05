using System.Data;
using Ayarla.Application.DTOs.Queue;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Application.Interfaces.Notifications;
using Ayarla.Application.Models.Notifications;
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
    private readonly IUserPushNotificationGateway _pushNotifications;

    public QueueManager(AppDbContext context, TimeProvider timeProvider)
        : this(context, timeProvider, NoOpPushNotificationGateway.Instance)
    {
    }

    public QueueManager(
        AppDbContext context,
        TimeProvider timeProvider,
        IUserPushNotificationGateway pushNotifications)
    {
        _context = context;
        _timeProvider = timeProvider;
        _pushNotifications = pushNotifications;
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
        try
        {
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
                        ?? throw new RequestValidationException("Daily quota is required."));
                    break;
                case QueueCapacityMode.SplitDay:
                    policy.ConfigureSplitDay(
                        request.MorningQuota
                            ?? throw new RequestValidationException("Morning quota is required."),
                        request.AfternoonQuota
                            ?? throw new RequestValidationException("Afternoon quota is required."),
                        request.AfternoonStartsAt
                            ?? throw new RequestValidationException(
                                "Afternoon start time is required."));
                    break;
                default:
                    throw new RequestValidationException(
                        "Unsupported queue capacity mode.");
            }
        }
        catch (ArgumentException exception)
        {
            throw new RequestValidationException(exception.Message);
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
            throw new RequestValidationException("Customer ID is required.");
        }

        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted);
        var reference = await GetQueueReferenceAsync(request.BusinessId, request.EmployeeServiceId);
        if (reference.Policy is null)
        {
            throw new ConflictException("Queue is not enabled for this service.");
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
            throw new ResourceNotFoundException("Active employee not found.");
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
            throw new ConflictException("You already have an active place in this queue.");
        }

        var admittedCount = await CountAdmittedAsync(
            reference.TenantId,
            request.EmployeeServiceId,
            localDate,
            period);
        if (admittedCount >= reference.Policy.GetQuota(period))
        {
            throw new ConflictException("The queue quota for this period is full.");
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
            throw new RequestValidationException("Customer ID is required.");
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
                item.IsActive)
            ?? throw new ResourceNotFoundException("Queue entry not found.");
        if (entry.CustomerId != customerId)
        {
            throw new ForbiddenException("You cannot cancel this queue entry.");
        }

        ExecuteQueueTransition(() => entry.Cancel(_timeProvider.GetUtcNow().UtcDateTime));
        await _context.SaveChangesAsync();
    }

    public async Task<IReadOnlyList<StaffQueueEntryDto>> GetStaffEntriesAsync(
        Guid userId,
        DateOnly? localDate,
        bool isOwner)
    {
        var tenantId = _context.TenantId
            ?? throw new ForbiddenException("A tenant context is required.");
        Guid? employeeId = null;
        if (!isOwner)
        {
            employeeId = await _context.Employees
                .Where(employee => employee.UserId == userId)
                .Select(employee => (Guid?)employee.Id)
                .SingleOrDefaultAsync()
                ?? throw new ForbiddenException("An active employee profile is required.");
        }

        var queueDate = localDate ?? DateOnly.FromDateTime(
            await GetTenantLocalNowAsync(tenantId));
        return await QueryStaffEntries()
            .Where(entry =>
                entry.QueueDate == queueDate &&
                (!employeeId.HasValue || entry.EmployeeId == employeeId.Value))
            .OrderBy(entry => entry.EmployeeName)
            .ThenBy(entry => entry.ServiceName)
            .ThenBy(entry => entry.QueueNumber)
            .ToListAsync();
    }

    public async Task<StaffQueueEntryDto> CallNextAsync(
        Guid userId,
        Guid employeeServiceId,
        bool isOwner)
    {
        var service = await EnsureStaffCanManageServiceAsync(userId, employeeServiceId, isOwner);
        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted);
        await LockEmployeeAsync(service.TenantId, service.EmployeeId);
        var localNow = await GetTenantLocalNowAsync(service.TenantId);
        var queueDate = DateOnly.FromDateTime(localNow);
        var policy = await _context.EmployeeQueuePolicies
            .SingleOrDefaultAsync(item => item.EmployeeServiceId == employeeServiceId)
            ?? throw new ConflictException("Queue is not enabled for this service.");
        var period = policy.ResolvePeriod(TimeOnly.FromDateTime(localNow));
        if (await _context.QueueEntries.AnyAsync(entry =>
            entry.EmployeeServiceId == employeeServiceId &&
            entry.QueueDate == queueDate &&
            entry.Period == period &&
            (entry.Status == QueueEntryStatus.Called ||
             entry.Status == QueueEntryStatus.Serving)))
        {
            throw new ConflictException(
                "Finish the currently called customer before calling the next one.");
        }

        var next = await _context.QueueEntries
            .Where(entry =>
                entry.EmployeeServiceId == employeeServiceId &&
                entry.QueueDate == queueDate &&
                entry.Period == period &&
                entry.Status == QueueEntryStatus.Waiting)
            .OrderBy(entry => entry.QueueNumber)
            .FirstOrDefaultAsync()
            ?? throw new ConflictException("There is no waiting customer in this queue.");
        ExecuteQueueTransition(() => next.Call(_timeProvider.GetUtcNow().UtcDateTime));
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
        var result = await GetStaffEntryAsync(next.Id);
        var businessName = await _context.Businesses
            .Where(business => business.TenantId == service.TenantId)
            .Select(business => business.Name)
            .SingleAsync();
        await _pushNotifications.SendAsync(new UserPushNotification(
            next.CustomerId,
            "Sıranız geldi",
            $"{businessName} · {service.ServiceName} için #{next.QueueNumber} numaralı sıranız çağrıldı.",
            new Dictionary<string, string>
            {
                ["type"] = "queue-called",
                ["queueEntryId"] = next.Id.ToString(),
                ["employeeServiceId"] = service.Id.ToString(),
                ["url"] = "/customer/appointments"
            },
            $"queue-called-{next.Id:N}"));
        return result;
    }

    public async Task<StaffQueueEntryDto> StartServiceAsync(
        Guid userId,
        Guid queueEntryId,
        bool isOwner)
    {
        var entry = await GetAuthorizedStaffEntryAsync(userId, queueEntryId, isOwner);
        ExecuteQueueTransition(() => entry.StartService(_timeProvider.GetUtcNow().UtcDateTime));
        await _context.SaveChangesAsync();
        return await GetStaffEntryAsync(entry.Id);
    }

    public async Task<StaffQueueEntryDto> CompleteServiceAsync(
        Guid userId,
        Guid queueEntryId,
        bool isOwner)
    {
        var entry = await GetAuthorizedStaffEntryAsync(userId, queueEntryId, isOwner);
        ExecuteQueueTransition(() => entry.Complete(_timeProvider.GetUtcNow().UtcDateTime));
        await _context.SaveChangesAsync();
        return await GetStaffEntryAsync(entry.Id);
    }

    private async Task<EmployeeServiceEntity> EnsureStaffCanManageServiceAsync(
        Guid userId,
        Guid employeeServiceId,
        bool isOwner)
    {
        var tenantId = _context.TenantId
            ?? throw new ForbiddenException("A tenant context is required.");
        var service = await _context.EmployeeServices
            .Include(item => item.Employee)
            .SingleOrDefaultAsync(item => item.Id == employeeServiceId)
            ?? throw new ResourceNotFoundException("Service not found.");
        if (service.TenantId != tenantId ||
            (!isOwner && service.Employee.UserId != userId))
        {
            throw new ForbiddenException("You cannot manage this queue.");
        }

        if (service.ApprovalStatus != ServiceApprovalStatus.Approved)
        {
            throw new ConflictException("Only an approved service can use a queue.");
        }

        return service;
    }

    private async Task<QueueEntry> GetAuthorizedStaffEntryAsync(
        Guid userId,
        Guid queueEntryId,
        bool isOwner)
    {
        var tenantId = _context.TenantId
            ?? throw new ForbiddenException("A tenant context is required.");
        var entry = await _context.QueueEntries
            .Include(item => item.Employee)
            .SingleOrDefaultAsync(item => item.Id == queueEntryId)
            ?? throw new ResourceNotFoundException("Queue entry not found.");
        if (entry.TenantId != tenantId || (!isOwner && entry.Employee.UserId != userId))
        {
            throw new ForbiddenException("You cannot manage this queue entry.");
        }

        return entry;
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
            ?? throw new ResourceNotFoundException("Business not found.");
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
            ?? throw new ResourceNotFoundException(
                "Approved service not found for this business.");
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
            CalledAtUtc = entry.CalledAtUtc.HasValue
                ? new DateTimeOffset(entry.CalledAtUtc.Value)
                : null,
            ServiceStartedAtUtc = entry.ServiceStartedAtUtc.HasValue
                ? new DateTimeOffset(entry.ServiceStartedAtUtc.Value)
                : null,
            CompletedAtUtc = entry.CompletedAtUtc.HasValue
                ? new DateTimeOffset(entry.CompletedAtUtc.Value)
                : null,
            CanCancel = entry.Status == QueueEntryStatus.Waiting
        };

    private IQueryable<StaffQueueEntryDto> QueryStaffEntries() =>
        _context.QueueEntries.AsNoTracking().Select(entry => new StaffQueueEntryDto
        {
            Id = entry.Id,
            EmployeeId = entry.EmployeeId,
            EmployeeName = entry.Employee.User.FirstName + " " + entry.Employee.User.LastName,
            EmployeeServiceId = entry.EmployeeServiceId,
            ServiceName = entry.EmployeeService.ServiceName,
            CustomerId = entry.CustomerId,
            CustomerName = entry.Customer.FirstName + " " + entry.Customer.LastName,
            QueueDate = entry.QueueDate,
            Period = entry.Period,
            QueueNumber = entry.QueueNumber,
            Status = entry.Status,
            JoinedAtUtc = new DateTimeOffset(entry.JoinedAtUtc),
            CalledAtUtc = entry.CalledAtUtc.HasValue
                ? new DateTimeOffset(entry.CalledAtUtc.Value)
                : null,
            ServiceStartedAtUtc = entry.ServiceStartedAtUtc.HasValue
                ? new DateTimeOffset(entry.ServiceStartedAtUtc.Value)
                : null,
            CanStart = entry.Status == QueueEntryStatus.Called,
            CanComplete = entry.Status == QueueEntryStatus.Serving
        });

    private Task<StaffQueueEntryDto> GetStaffEntryAsync(Guid entryId) =>
        QueryStaffEntries().SingleAsync(entry => entry.Id == entryId);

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

    private async Task<DateTime> GetTenantLocalNowAsync(Guid tenantId)
    {
        var timeZoneId = await _context.Businesses
            .Where(business => business.TenantId == tenantId)
            .Select(business => business.TimeZoneId)
            .SingleAsync();
        return GetLocalNow(timeZoneId);
    }

    private async Task LockEmployeeAsync(Guid tenantId, Guid employeeId)
    {
        var lockedEmployees = await _context.Employees
            .IgnoreQueryFilters()
            .Where(employee =>
                employee.TenantId == tenantId &&
                employee.Id == employeeId &&
                employee.IsActive)
            .ExecuteUpdateAsync(setters => setters.SetProperty(
                employee => employee.BookingRevision,
                employee => employee.BookingRevision + 1));
        if (lockedEmployees != 1)
        {
            throw new ResourceNotFoundException("Active employee not found.");
        }
    }

    private static void ExecuteQueueTransition(Action transition)
    {
        try
        {
            transition();
        }
        catch (InvalidOperationException exception)
        {
            throw new ConflictException(exception.Message, exception);
        }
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

    private sealed class NoOpPushNotificationGateway : IUserPushNotificationGateway
    {
        public static NoOpPushNotificationGateway Instance { get; } = new();

        public Task SendAsync(
            UserPushNotification notification,
            CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}

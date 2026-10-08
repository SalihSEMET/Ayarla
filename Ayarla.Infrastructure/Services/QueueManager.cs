using System.Data;
using Ayarla.Application.DTOs.Queue;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces.Notifications;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Application.Models.Notifications;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using EmployeeServiceEntity = Ayarla.Domain.Entities.Tenant.EmployeeService;

namespace Ayarla.Infrastructure.Services;

public sealed class QueueManager : IQueueManager
{
    private static readonly QueueEntryStatus[] CapacityConsumingStatuses =
    [QueueEntryStatus.Waiting, QueueEntryStatus.Called, QueueEntryStatus.Serving, QueueEntryStatus.Completed];
    private static readonly QueueEntryStatus[] ActiveFlowStatuses =
    [QueueEntryStatus.Waiting, QueueEntryStatus.Called, QueueEntryStatus.Serving];
    private readonly AppDbContext _context;
    private readonly TimeProvider _timeProvider;
    private readonly IUserPushNotificationGateway _pushNotifications;
    private readonly QueueLifecycleOptions _options;
    private readonly QueueLifecycleService _lifecycle;
    private readonly ILogger<QueueManager> _logger;

    public QueueManager(AppDbContext context, TimeProvider timeProvider)
        : this(context, timeProvider, NoOpPushNotificationGateway.Instance, new QueueLifecycleOptions()) { }

    public QueueManager(AppDbContext context, TimeProvider timeProvider, IUserPushNotificationGateway pushNotifications)
        : this(context, timeProvider, pushNotifications, new QueueLifecycleOptions()) { }

    public QueueManager(AppDbContext context, TimeProvider timeProvider,
        IUserPushNotificationGateway pushNotifications, QueueLifecycleOptions options, ILogger<QueueManager>? logger = null)
    {
        if (options.CalledTimeoutMinutes is < 1 or > 120 || options.BatchSize is < 1 or > 1000)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Invalid queue lifecycle settings.");
        }
        _context = context;
        _timeProvider = timeProvider;
        _pushNotifications = pushNotifications;
        _options = options;
        _lifecycle = new QueueLifecycleService(context, timeProvider, options);
        _logger = logger ?? NullLogger<QueueManager>.Instance;
    }

    public async Task<QueuePolicyDto?> GetPolicyAsync(Guid userId, Guid employeeServiceId, bool isOwner)
    {
        await EnsureStaffCanManageServiceAsync(userId, employeeServiceId, isOwner);
        var tenantId = RequiredTenantId();
        var policy = await PolicyQuery().SingleOrDefaultAsync(item =>
            item.TenantId == tenantId && item.EmployeeServiceId == employeeServiceId && item.IsActive);
        return policy is null ? null : ToPolicyDto(policy);
    }

    public async Task<QueuePolicyDto> ConfigurePolicyAsync(Guid userId, UpsertQueuePolicyDto request, bool isOwner)
    {
        var service = await EnsureStaffCanManageServiceAsync(userId, request.EmployeeServiceId, isOwner);
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await QueueLifecycleService.AcquireLocksAsync(_context, service.TenantId, service.EmployeeId);
        service = await EnsureStaffCanManageServiceAsync(userId, request.EmployeeServiceId, isOwner);
        if (!service.IsActive || !service.Employee.IsActive || service.ApprovalStatus != ServiceApprovalStatus.Approved)
        {
            throw new ConflictException("Only an active approved service can use a queue.");
        }
        var policy = await _context.EmployeeQueuePolicies.IgnoreQueryFilters()
            .SingleOrDefaultAsync(item => item.TenantId == service.TenantId && item.EmployeeServiceId == service.Id);
        if (policy is not null) { await _context.Entry(policy).ReloadAsync(); }
        try
        {
            if (policy is null)
            {
                policy = EmployeeQueuePolicy.CreateDaily(service.TenantId, service.EmployeeId, service.Id, 1);
                _context.EmployeeQueuePolicies.Add(policy);
            }
            switch (request.CapacityMode)
            {
                case QueueCapacityMode.Daily:
                    policy.ConfigureDaily(request.DailyQuota
                        ?? throw new RequestValidationException("Daily quota is required."));
                    break;
                case QueueCapacityMode.SplitDay:
                    policy.ConfigureSplitDay(
                        request.MorningQuota ?? throw new RequestValidationException("Morning quota is required."),
                        request.AfternoonQuota ?? throw new RequestValidationException("Afternoon quota is required."),
                        request.AfternoonStartsAt ?? throw new RequestValidationException("Afternoon start time is required."));
                    break;
                default: throw new RequestValidationException("Unsupported queue capacity mode.");
            }
        }
        catch (ArgumentException exception) { throw new RequestValidationException(exception.Message); }
        policy.IsActive = true;
        policy.UpdatedAt = UtcNow();
        await _context.SaveChangesAsync();
        await _lifecycle.ReconcileEmployeeUnderLockAsync(service.TenantId, service.EmployeeId);
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
        return ToPolicyDto(await PolicyQuery().SingleAsync(item => item.Id == policy.Id));
    }

    public async Task DisablePolicyAsync(Guid userId, Guid employeeServiceId, bool isOwner)
    {
        var service = await EnsureStaffCanManageServiceAsync(userId, employeeServiceId, isOwner);
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await QueueLifecycleService.AcquireLocksAsync(_context, service.TenantId, service.EmployeeId);
        await EnsureStaffCanManageServiceAsync(userId, employeeServiceId, isOwner);
        var policy = await _context.EmployeeQueuePolicies.IgnoreQueryFilters()
            .SingleOrDefaultAsync(item => item.TenantId == service.TenantId && item.EmployeeServiceId == employeeServiceId);
        if (policy is not null)
        {
            await _context.Entry(policy).ReloadAsync();
            policy.IsActive = false;
            policy.UpdatedAt = UtcNow();
            await _context.SaveChangesAsync();
        }
        await _lifecycle.ReconcileEmployeeUnderLockAsync(service.TenantId, service.EmployeeId);
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    public async Task<QueueAvailabilityDto> GetAvailabilityAsync(Guid businessId, Guid employeeServiceId)
    {
        var reference = await GetQueueReferenceAsync(businessId, employeeServiceId);
        await _lifecycle.ReconcileEmployeeAsync(reference.Business.TenantId, reference.Service.EmployeeId);
        reference = await GetQueueReferenceAsync(businessId, employeeServiceId);
        var window = ResolveWindow(reference);
        var enabled = reference.Policy is { IsActive: true } && reference.Service.IsActive &&
            reference.Service.ApprovalStatus == ServiceApprovalStatus.Approved;
        var capacity = enabled && window.Period.HasValue ? reference.Policy!.GetQuota(window.Period.Value) : 0;
        var admitted = window.Period.HasValue
            ? await CountAdmittedAsync(reference.Business.TenantId, employeeServiceId, window.LocalDate, window.Period.Value) : 0;
        var remaining = Math.Max(0, capacity - admitted);
        var estimate = window.IsOpen ? await EstimateWaitAsync(reference.Business.TenantId,
            reference.Service.EmployeeId, employeeServiceId, window.LocalDate, window.Period!.Value, null) : new WaitEstimate(0, 0);
        return new QueueAvailabilityDto
        {
            BusinessId = businessId, EmployeeServiceId = employeeServiceId, IsEnabled = enabled,
            TimeZoneId = reference.Business.TimeZoneId,
            CanJoin = window.IsOpen && remaining > 0,
            UnavailableReason = window.UnavailableReason ?? (remaining == 0 ? "queue-full" : null),
            WindowStartsAtUtc = UtcOffset(window.StartsAtUtc), WindowEndsAtUtc = UtcOffset(window.EndsAtUtc),
            LocalDate = window.LocalDate, Period = window.Period, Capacity = capacity, AdmittedCount = admitted,
            RemainingCapacity = remaining, EstimatedWaitMinutes = estimate.Minutes
        };
    }

    public async Task<QueueEntryDto> JoinAsync(Guid customerId, JoinQueueDto request)
    {
        await EnsureCustomerAsync(customerId);
        var reference = await GetQueueReferenceAsync(request.BusinessId, request.EmployeeServiceId);
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await CustomerBookingLock.AcquireAsync(_context, customerId);
        await QueueLifecycleService.AcquireLocksAsync(_context, reference.Business.TenantId, reference.Service.EmployeeId);
        await _lifecycle.ReconcileEmployeeUnderLockAsync(reference.Business.TenantId, reference.Service.EmployeeId);
        await _context.SaveChangesAsync();
        var joinedAtUtc = UtcNow();
        reference = await GetQueueReferenceAsync(request.BusinessId, request.EmployeeServiceId, joinedAtUtc);
        var window = ResolveWindow(reference, joinedAtUtc);
        try
        {
            EnsureOpen(window);
            if (await _context.QueueEntries.IgnoreQueryFilters().AnyAsync(entry =>
                entry.TenantId == reference.Business.TenantId && entry.EmployeeServiceId == request.EmployeeServiceId &&
                entry.CustomerId == customerId && entry.IsActive && ActiveFlowStatuses.Contains(entry.Status)))
            {
                throw new ConflictException("You already have an active place in this queue.");
            }
            var admitted = await CountAdmittedAsync(reference.Business.TenantId, request.EmployeeServiceId,
                window.LocalDate, window.Period!.Value);
            if (admitted >= reference.Policy!.GetQuota(window.Period.Value))
            {
                throw new ConflictException("The queue quota for this period is full.");
            }
        }
        catch (ConflictException)
        {
            // Persist expiry even when the new admission is rejected.
            await transaction.CommitAsync();
            throw;
        }
        var lastNumber = await _context.QueueEntries.IgnoreQueryFilters()
            .Where(entry => entry.TenantId == reference.Business.TenantId &&
                entry.EmployeeServiceId == request.EmployeeServiceId && entry.QueueDate == window.LocalDate)
            .MaxAsync(entry => (int?)entry.QueueNumber) ?? 0;
        var waitingSinceUtc = await AllocateWaitingPositionAsync(reference.Business.TenantId,
            request.EmployeeServiceId, window.LocalDate, window.Period!.Value, joinedAtUtc);
        var entry = QueueEntry.Create(reference.Business.TenantId, reference.Policy!.Id,
            reference.Service.EmployeeId, request.EmployeeServiceId, customerId, window.LocalDate,
            window.Period!.Value, lastNumber + 1, joinedAtUtc, window.EndsAtUtc!.Value, waitingSinceUtc);
        _context.QueueEntries.Add(entry);
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
        return await GetEntryDtoAsync(entry.Id, customerId);
    }

    public async Task<IReadOnlyList<QueueEntryDto>> GetCustomerEntriesAsync(Guid customerId)
    {
        await EnsureCustomerAsync(customerId);
        var activeEmployees = await _context.QueueEntries.IgnoreQueryFilters().AsNoTracking()
            .Where(entry => entry.CustomerId == customerId && entry.IsActive &&
                (entry.Status == QueueEntryStatus.Waiting || entry.Status == QueueEntryStatus.Called))
            .Select(entry => new { entry.TenantId, entry.EmployeeId }).Distinct()
            .OrderBy(entry => entry.TenantId).ThenBy(entry => entry.EmployeeId).ToListAsync();
        foreach (var employee in activeEmployees)
        {
            await _lifecycle.ReconcileEmployeeAsync(employee.TenantId, employee.EmployeeId);
        }
        var rows = await EntryQuery().Where(entry => entry.CustomerId == customerId && entry.IsActive)
            .OrderByDescending(entry => entry.QueueDate).ThenByDescending(entry => entry.QueueNumber).ToListAsync();
        var tenantIds = rows.Select(entry => entry.TenantId).Distinct().ToArray();
        var businesses = await _context.Businesses.IgnoreQueryFilters().AsNoTracking()
            .Where(business => tenantIds.Contains(business.TenantId)).ToDictionaryAsync(business => business.TenantId);
        var result = rows.Select(entry => ToCustomerDto(entry, businesses[entry.TenantId])).ToList();
        await PopulatePositionsAsync(result, rows);
        return result;
    }

    public async Task CancelAsync(Guid customerId, Guid queueEntryId)
    {
        await EnsureCustomerAsync(customerId);
        var identity = await _context.QueueEntries.IgnoreQueryFilters().AsNoTracking()
            .SingleOrDefaultAsync(entry => entry.Id == queueEntryId && entry.IsActive)
            ?? throw new ResourceNotFoundException("Queue entry not found.");
        if (identity.CustomerId != customerId) { throw new ForbiddenException("You cannot cancel this queue entry."); }
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await QueueLifecycleService.AcquireLocksAsync(_context, identity.TenantId, identity.EmployeeId);
        await _lifecycle.ReconcileEmployeeUnderLockAsync(identity.TenantId, identity.EmployeeId);
        await _context.SaveChangesAsync();
        var entry = await LoadTrackedEntryAsync(queueEntryId);
        try { ExecuteQueueTransition(() => entry.Cancel(UtcNow())); }
        catch (ConflictException) { await transaction.CommitAsync(); throw; }
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    public async Task<IReadOnlyList<StaffQueueEntryDto>> GetStaffEntriesAsync(Guid userId, DateOnly? localDate, bool isOwner)
    {
        var employeeId = await EnsureStaffContextAsync(userId, isOwner);
        var tenantId = RequiredTenantId();
        var business = await GetTenantBusinessAsync(tenantId);
        var queueDate = localDate ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(
            UtcNow(), TimeZoneInfo.FindSystemTimeZoneById(business.TimeZoneId)));
        var activeEmployees = await _context.QueueEntries.IgnoreQueryFilters().AsNoTracking()
            .Where(entry => entry.TenantId == tenantId && entry.IsActive &&
                (!employeeId.HasValue || entry.EmployeeId == employeeId.Value) &&
                (entry.Status == QueueEntryStatus.Waiting || entry.Status == QueueEntryStatus.Called))
            .Select(entry => entry.EmployeeId).Distinct().OrderBy(id => id).ToListAsync();
        foreach (var id in activeEmployees) { await _lifecycle.ReconcileEmployeeAsync(tenantId, id); }
        var entries = await EntryQuery().Where(entry => entry.TenantId == tenantId && entry.IsActive &&
            (entry.QueueDate == queueDate || (!localDate.HasValue && entry.Status == QueueEntryStatus.Serving)) &&
            (!employeeId.HasValue || entry.EmployeeId == employeeId.Value))
            .OrderBy(entry => entry.Employee.User.FirstName).ThenBy(entry => entry.EmployeeService.ServiceName)
            .ThenBy(entry => entry.WaitingSinceUtc).ThenBy(entry => entry.QueueNumber).ToListAsync();
        return entries.Select(entry => ToStaffDto(entry, business.TimeZoneId)).ToList();
    }

    public async Task<StaffQueueEntryDto> CallNextAsync(Guid userId, Guid employeeServiceId, bool isOwner)
    {
        var service = await EnsureStaffCanManageServiceAsync(userId, employeeServiceId, isOwner);
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await QueueLifecycleService.AcquireLocksAsync(_context, service.TenantId, service.EmployeeId);
        service = await EnsureStaffCanManageServiceAsync(userId, employeeServiceId, isOwner);
        await _lifecycle.ReconcileEmployeeUnderLockAsync(service.TenantId, service.EmployeeId);
        await _context.SaveChangesAsync();
        QueueEntry next;
        try
        {
            var business = await GetTenantBusinessAsync(service.TenantId);
            var calledAtUtc = UtcNow();
            var window = ResolveWindow(await GetQueueReferenceAsync(business.Id, employeeServiceId, calledAtUtc), calledAtUtc);
            EnsureOpen(window);
            if (await HasEmployeeBlockerAsync(service.TenantId, service.EmployeeId))
            {
                throw new ConflictException("Finish the employee's called customer or current service before calling another.");
            }
            next = await _context.QueueEntries.IgnoreQueryFilters()
                .Where(entry => entry.TenantId == service.TenantId && entry.EmployeeServiceId == employeeServiceId &&
                    entry.QueueDate == window.LocalDate && entry.Period == window.Period &&
                    entry.IsActive && entry.Status == QueueEntryStatus.Waiting)
                .OrderBy(entry => entry.WaitingSinceUtc).ThenBy(entry => entry.QueueNumber).FirstOrDefaultAsync()
                ?? throw new ConflictException("There is no waiting customer in this queue.");
            await _context.Entry(next).ReloadAsync();
            ExecuteQueueTransition(() => next.Call(calledAtUtc, _options.CalledTimeoutMinutes));
        }
        catch (ConflictException) { await transaction.CommitAsync(); throw; }
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
        var result = await GetStaffEntryAsync(next.Id);
        await NotifyCalledAsync(next, service);
        return result;
    }

    public Task<StaffQueueEntryDto> StartServiceAsync(Guid userId, Guid queueEntryId, bool isOwner) =>
        ExecuteStaffActionAsync(userId, queueEntryId, isOwner, StaffQueueAction.Start);
    public Task<StaffQueueEntryDto> CompleteServiceAsync(Guid userId, Guid queueEntryId, bool isOwner) =>
        ExecuteStaffActionAsync(userId, queueEntryId, isOwner, StaffQueueAction.Complete);
    public Task<StaffQueueEntryDto> RecallAsync(Guid userId, Guid queueEntryId, bool isOwner) =>
        ExecuteStaffActionAsync(userId, queueEntryId, isOwner, StaffQueueAction.Recall);
    public Task<StaffQueueEntryDto> MarkNoShowAsync(Guid userId, Guid queueEntryId, bool isOwner) =>
        ExecuteStaffActionAsync(userId, queueEntryId, isOwner, StaffQueueAction.NoShow);
    public Task<StaffQueueEntryDto> ReturnToQueueAsync(Guid userId, Guid queueEntryId, bool isOwner) =>
        ExecuteStaffActionAsync(userId, queueEntryId, isOwner, StaffQueueAction.Return);

    private async Task<StaffQueueEntryDto> ExecuteStaffActionAsync(
        Guid userId, Guid queueEntryId, bool isOwner, StaffQueueAction action)
    {
        var identity = await GetAuthorizedStaffEntryAsync(userId, queueEntryId, isOwner);
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await QueueLifecycleService.AcquireLocksAsync(_context, identity.TenantId, identity.EmployeeId);
        await _lifecycle.ReconcileEmployeeUnderLockAsync(identity.TenantId, identity.EmployeeId);
        await _context.SaveChangesAsync();
        await GetAuthorizedStaffEntryAsync(userId, queueEntryId, isOwner);
        var entry = await LoadTrackedEntryAsync(queueEntryId);
        var waitingSince = UtcNow();
        if (action == StaffQueueAction.Return)
        {
            waitingSince = await AllocateWaitingPositionAsync(entry.TenantId, entry.EmployeeServiceId,
                entry.QueueDate, entry.Period, waitingSince);
        }
        try
        {
            if (action == StaffQueueAction.Start && await HasEmployeeBlockerAsync(entry.TenantId, entry.EmployeeId, entry.Id))
            {
                throw new ConflictException("This employee already has another called customer or service.");
            }
            ExecuteQueueTransition(() =>
            {
                var now = UtcNow();
                switch (action)
                {
                    case StaffQueueAction.Start: entry.StartService(now); break;
                    case StaffQueueAction.Complete: entry.Complete(now); break;
                    case StaffQueueAction.Recall: entry.Recall(now, _options.CalledTimeoutMinutes); break;
                    case StaffQueueAction.NoShow: entry.MarkNoShow(now); break;
                    case StaffQueueAction.Return: entry.ReturnToQueue(now, waitingSince < now ? now : waitingSince); break;
                }
            });
        }
        catch (ConflictException) { await transaction.CommitAsync(); throw; }
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
        if (action == StaffQueueAction.Recall)
        {
            var service = await _context.EmployeeServices.IgnoreQueryFilters().AsNoTracking()
                .SingleAsync(item => item.Id == entry.EmployeeServiceId && item.TenantId == entry.TenantId);
            await NotifyCalledAsync(entry, service);
        }
        return await GetStaffEntryAsync(entry.Id);
    }

    private async Task<Guid?> EnsureStaffContextAsync(Guid userId, bool isOwner)
    {
        var tenantId = RequiredTenantId();
        if (userId == Guid.Empty) { throw new ForbiddenException("An authenticated user is required."); }
        if (isOwner)
        {
            if (!await _context.Businesses.IgnoreQueryFilters().AsNoTracking()
                .AnyAsync(item => item.TenantId == tenantId && item.OwnerId == userId))
            {
                throw new ForbiddenException("You do not own this business.");
            }
            return null;
        }
        return await _context.Employees.IgnoreQueryFilters().AsNoTracking()
            .Where(item => item.TenantId == tenantId && item.IsActive && item.UserId == userId)
            .Select(item => (Guid?)item.Id).SingleOrDefaultAsync()
            ?? throw new ForbiddenException("An active employee profile is required.");
    }

    private async Task<EmployeeServiceEntity> EnsureStaffCanManageServiceAsync(Guid userId, Guid employeeServiceId, bool isOwner)
    {
        var employeeId = await EnsureStaffContextAsync(userId, isOwner);
        var tenantId = RequiredTenantId();
        var service = await _context.EmployeeServices.IgnoreQueryFilters().AsNoTracking().Include(item => item.Employee)
            .SingleOrDefaultAsync(item => item.TenantId == tenantId && item.Id == employeeServiceId)
            ?? throw new ResourceNotFoundException("Service not found.");
        if (employeeId.HasValue && service.EmployeeId != employeeId.Value)
        {
            throw new ForbiddenException("You cannot manage this queue.");
        }
        return service;
    }

    private async Task<QueueEntry> GetAuthorizedStaffEntryAsync(Guid userId, Guid queueEntryId, bool isOwner)
    {
        var employeeId = await EnsureStaffContextAsync(userId, isOwner);
        var tenantId = RequiredTenantId();
        var entry = await _context.QueueEntries.IgnoreQueryFilters().AsNoTracking()
            .SingleOrDefaultAsync(item => item.TenantId == tenantId && item.Id == queueEntryId && item.IsActive)
            ?? throw new ResourceNotFoundException("Queue entry not found.");
        if (employeeId.HasValue && entry.EmployeeId != employeeId.Value)
        {
            throw new ForbiddenException("You cannot manage this queue entry.");
        }
        return entry;
    }

    private async Task EnsureCustomerAsync(Guid customerId)
    {
        if (customerId == Guid.Empty) { throw new RequestValidationException("Customer ID is required."); }
        if (!await _context.Users.IgnoreQueryFilters().AsNoTracking().AnyAsync(user => user.Id == customerId && user.IsActive))
        {
            throw new ForbiddenException("An active customer account is required.");
        }
    }

    private async Task<QueueReference> GetQueueReferenceAsync(Guid businessId, Guid employeeServiceId, DateTime? atUtc = null)
    {
        var referenceTime = atUtc ?? UtcNow();
        var business = await _context.Businesses.IgnoreQueryFilters().AsNoTracking()
            .Include(item => item.Tenant).Include(item => item.OpeningHours).SingleOrDefaultAsync(item => item.Id == businessId && item.IsActive && item.VerificationStatus == BusinessVerificationStatus.Verified && item.Owner.IsActive && !item.Owner.IsTrustSuspended)
            ?? throw new ResourceNotFoundException("Business not found.");
        var service = await _context.EmployeeServices.IgnoreQueryFilters().AsNoTracking()
            .Include(item => item.Employee)
            .SingleOrDefaultAsync(item => item.Id == employeeServiceId && item.TenantId == business.TenantId)
            ?? throw new ResourceNotFoundException("Service not found for this business.");
        var policy = await _context.EmployeeQueuePolicies.IgnoreQueryFilters().AsNoTracking()
            .SingleOrDefaultAsync(item => item.EmployeeServiceId == employeeServiceId && item.TenantId == business.TenantId);
        var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(referenceTime, TimeZoneInfo.FindSystemTimeZoneById(business.TimeZoneId)));
        var schedules = await _context.EmployeeSchedules.IgnoreQueryFilters().AsNoTracking()
            .Where(item => item.TenantId == business.TenantId && item.EmployeeId == service.EmployeeId && item.IsActive && item.WorkDate == date)
            .ToListAsync();
        var exceptions = await _context.AvailabilityExceptions.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.IsActive && x.TenantId == business.TenantId && (x.EmployeeId == null || x.EmployeeId == service.EmployeeId))
            .ToListAsync();
        return new QueueReference(business, service, policy, schedules, exceptions);
    }

    private Task<Business> GetTenantBusinessAsync(Guid tenantId) => _context.Businesses.IgnoreQueryFilters().AsNoTracking()
        .SingleAsync(item => item.TenantId == tenantId);
    private QueueWindow ResolveWindow(QueueReference reference, DateTime? atUtc = null) => QueueWindowResolver.Resolve(
        reference.Business, reference.Service, reference.Policy, reference.Schedules, atUtc ?? UtcNow(), reference.Exceptions);
    private static void EnsureOpen(QueueWindow window)
    {
        if (!window.IsOpen)
        {
            throw new ConflictException(window.UnavailableReason switch
            {
                "business-closed" => "The business is currently closed.",
                "employee-unavailable" => "The employee is not currently scheduled to work.",
                _ => "Queue is not enabled for this service."
            });
        }
    }
    private Task<bool> HasEmployeeBlockerAsync(Guid tenantId, Guid employeeId, Guid? exceptEntryId = null) =>
        _context.QueueEntries.IgnoreQueryFilters().AnyAsync(entry => entry.TenantId == tenantId &&
            entry.EmployeeId == employeeId && entry.IsActive && entry.Id != exceptEntryId &&
            (entry.Status == QueueEntryStatus.Called || entry.Status == QueueEntryStatus.Serving));
    private Task<int> CountAdmittedAsync(Guid tenantId, Guid serviceId, DateOnly date, QueuePeriod period) =>
        _context.QueueEntries.IgnoreQueryFilters().CountAsync(entry => entry.TenantId == tenantId &&
            entry.EmployeeServiceId == serviceId && entry.QueueDate == date && entry.Period == period &&
            entry.IsActive && CapacityConsumingStatuses.Contains(entry.Status));
    private async Task<DateTime> AllocateWaitingPositionAsync(
        Guid tenantId, Guid serviceId, DateOnly date, QueuePeriod period, DateTime now)
    {
        var lastWaiting = await _context.QueueEntries.IgnoreQueryFilters()
            .Where(item => item.TenantId == tenantId && item.EmployeeServiceId == serviceId &&
                item.QueueDate == date && item.Period == period && item.IsActive && item.Status == QueueEntryStatus.Waiting)
            .MaxAsync(item => (DateTime?)item.WaitingSinceUtc);
        return lastWaiting.HasValue && lastWaiting.Value >= now
            ? DateTime.SpecifyKind(lastWaiting.Value.AddTicks(1), DateTimeKind.Utc) : now;
    }
    private IQueryable<EmployeeQueuePolicy> PolicyQuery() => _context.EmployeeQueuePolicies.IgnoreQueryFilters().AsNoTracking()
        .Include(item => item.Employee).ThenInclude(item => item.User).Include(item => item.EmployeeService);
    private IQueryable<QueueEntry> EntryQuery() => _context.QueueEntries.IgnoreQueryFilters().AsNoTracking()
        .Include(item => item.Employee).ThenInclude(item => item.User).Include(item => item.EmployeeService).Include(item => item.Customer);
    private async Task<QueueEntry> LoadTrackedEntryAsync(Guid id)
    {
        var entry = await _context.QueueEntries.IgnoreQueryFilters().SingleAsync(item => item.Id == id && item.IsActive);
        await _context.Entry(entry).ReloadAsync();
        return entry;
    }
    private async Task<StaffQueueEntryDto> GetStaffEntryAsync(Guid entryId)
    {
        var tenantId = RequiredTenantId();
        var business = await GetTenantBusinessAsync(tenantId);
        return ToStaffDto(await EntryQuery().SingleAsync(entry => entry.Id == entryId && entry.TenantId == tenantId), business.TimeZoneId);
    }
    private async Task<QueueEntryDto> GetEntryDtoAsync(Guid entryId, Guid customerId)
    {
        var entry = await EntryQuery().SingleAsync(item => item.Id == entryId && item.CustomerId == customerId);
        var result = ToCustomerDto(entry, await GetTenantBusinessAsync(entry.TenantId));
        await PopulatePositionsAsync([result], [entry]);
        return result;
    }
    private async Task PopulatePositionsAsync(IReadOnlyList<QueueEntryDto> result, IReadOnlyList<QueueEntry> entries)
    {
        foreach (var entry in entries.Where(item => item.Status == QueueEntryStatus.Waiting))
        {
            var dto = result.Single(item => item.Id == entry.Id);
            var estimate = await EstimateWaitAsync(entry.TenantId, entry.EmployeeId, entry.EmployeeServiceId, entry.QueueDate, entry.Period, entry);
            dto.PeopleAhead = estimate.People;
            dto.EstimatedWaitMinutes = estimate.Minutes;
        }
    }
    private async Task<WaitEstimate> EstimateWaitAsync(Guid tenantId, Guid employeeId, Guid serviceId,
        DateOnly date, QueuePeriod period, QueueEntry? target)
    {
        var candidates = await _context.QueueEntries.IgnoreQueryFilters().AsNoTracking().Include(item => item.EmployeeService)
            .Where(entry => entry.TenantId == tenantId && entry.EmployeeId == employeeId && entry.IsActive &&
                (entry.Status == QueueEntryStatus.Called || entry.Status == QueueEntryStatus.Serving ||
                 (entry.Status == QueueEntryStatus.Waiting && entry.EmployeeServiceId == serviceId && entry.QueueDate == date && entry.Period == period)))
            .ToListAsync();
        var minutes = 0d;
        var people = 0;
        var now = UtcNow();
        foreach (var candidate in candidates)
        {
            if (target is not null && (candidate.Id == target.Id || (candidate.Status == QueueEntryStatus.Waiting &&
                (candidate.WaitingSinceUtc > target.WaitingSinceUtc ||
                 (candidate.WaitingSinceUtc == target.WaitingSinceUtc && candidate.QueueNumber >= target.QueueNumber))))) { continue; }
            people++;
            var duration = (candidate.EmployeeService.DurationInMinutes ?? candidate.EmployeeService.ProposedDurationInMinutes)
                + (candidate.EmployeeService.BufferInMinutes ?? candidate.EmployeeService.ProposedBufferInMinutes);
            minutes += candidate.Status == QueueEntryStatus.Serving && candidate.ServiceStartedAtUtc.HasValue
                ? Math.Max(0, duration - Math.Max(0, (now - candidate.ServiceStartedAtUtc.Value).TotalMinutes)) : duration;
        }
        return new WaitEstimate(people, (int)Math.Min(int.MaxValue, Math.Ceiling(minutes)));
    }

    private QueueEntryDto ToCustomerDto(QueueEntry entry, Business business) => new()
    {
        Id = entry.Id, BusinessId = business.Id, BusinessName = business.Name, EmployeeId = entry.EmployeeId,
        TimeZoneId = business.TimeZoneId,
        EmployeeName = FullName(entry.Employee.User), EmployeeServiceId = entry.EmployeeServiceId, ServiceName = entry.EmployeeService.ServiceName,
        QueueDate = entry.QueueDate, Period = entry.Period, QueueNumber = entry.QueueNumber, Status = entry.Status,
        JoinedAtUtc = UtcOffset(entry.JoinedAtUtc), WaitingSinceUtc = UtcOffset(entry.WaitingSinceUtc), WindowEndsAtUtc = UtcOffset(entry.WindowEndsAtUtc),
        CalledAtUtc = UtcOffset(entry.CalledAtUtc), CalledExpiresAtUtc = UtcOffset(entry.CalledExpiresAtUtc),
        ServiceStartedAtUtc = UtcOffset(entry.ServiceStartedAtUtc), CompletedAtUtc = UtcOffset(entry.CompletedAtUtc),
        ExpiredAtUtc = UtcOffset(entry.ExpiredAtUtc), NoShowAtUtc = UtcOffset(entry.NoShowAtUtc),
        CanCancel = entry.Status == QueueEntryStatus.Waiting && entry.WindowEndsAtUtc > UtcNow()
    };
    private StaffQueueEntryDto ToStaffDto(QueueEntry entry, string timeZoneId)
    {
        var called = entry.Status == QueueEntryStatus.Called && entry.WindowEndsAtUtc > UtcNow() && entry.CalledExpiresAtUtc > UtcNow();
        return new StaffQueueEntryDto
        {
            Id = entry.Id, EmployeeId = entry.EmployeeId, EmployeeName = FullName(entry.Employee.User),
            TimeZoneId = timeZoneId,
            EmployeeServiceId = entry.EmployeeServiceId, ServiceName = entry.EmployeeService.ServiceName,
            CustomerId = entry.CustomerId, CustomerName = FullName(entry.Customer), QueueDate = entry.QueueDate,
            Period = entry.Period, QueueNumber = entry.QueueNumber, Status = entry.Status,
            JoinedAtUtc = UtcOffset(entry.JoinedAtUtc), WaitingSinceUtc = UtcOffset(entry.WaitingSinceUtc), WindowEndsAtUtc = UtcOffset(entry.WindowEndsAtUtc),
            CalledAtUtc = UtcOffset(entry.CalledAtUtc), CalledExpiresAtUtc = UtcOffset(entry.CalledExpiresAtUtc),
            ServiceStartedAtUtc = UtcOffset(entry.ServiceStartedAtUtc), CompletedAtUtc = UtcOffset(entry.CompletedAtUtc),
            ExpiredAtUtc = UtcOffset(entry.ExpiredAtUtc), NoShowAtUtc = UtcOffset(entry.NoShowAtUtc),
            CanStart = called, CanComplete = entry.Status == QueueEntryStatus.Serving, CanRecall = called,
            CanMarkNoShow = called, CanReturnToQueue = called
        };
    }
    private async Task NotifyCalledAsync(QueueEntry entry, EmployeeServiceEntity service)
    {
        var business = await GetTenantBusinessAsync(entry.TenantId);
        try
        {
            await _pushNotifications.SendAsync(new UserPushNotification(entry.CustomerId, "Sıranız geldi",
                $"{business.Name} · {service.ServiceName} için #{entry.QueueNumber} numaralı sıranız çağrıldı.",
                new Dictionary<string, string>
                {
                    ["type"] = "queue-called", ["queueEntryId"] = entry.Id.ToString(),
                    ["employeeServiceId"] = service.Id.ToString(), ["url"] = "/customer/appointments"
                }, $"queue-called-{entry.Id:N}-{entry.CalledAtUtc!.Value.Ticks}"));
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Queue call push notification failed for entry {QueueEntryId}.", entry.Id);
        }
    }
    private static void ExecuteQueueTransition(Action transition)
    {
        try { transition(); }
        catch (InvalidOperationException exception) { throw new ConflictException(exception.Message, exception); }
    }
    private Guid RequiredTenantId() => _context.TenantId ?? throw new ForbiddenException("A tenant context is required.");
    private DateTime UtcNow() => _timeProvider.GetUtcNow().UtcDateTime;
    private static DateTimeOffset UtcOffset(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));
    private static DateTimeOffset? UtcOffset(DateTime? value) => value.HasValue ? UtcOffset(value.Value) : null;
    private static string FullName(AppUser user) => user.FirstName + " " + user.LastName;
    private static QueuePolicyDto ToPolicyDto(EmployeeQueuePolicy policy) => new()
    {
        Id = policy.Id, EmployeeId = policy.EmployeeId, EmployeeServiceId = policy.EmployeeServiceId,
        EmployeeName = FullName(policy.Employee.User), ServiceName = policy.EmployeeService.ServiceName,
        CapacityMode = policy.CapacityMode, DailyQuota = policy.DailyQuota, MorningQuota = policy.MorningQuota,
        AfternoonQuota = policy.AfternoonQuota, AfternoonStartsAt = policy.AfternoonStartsAt
    };
    private sealed record QueueReference(Business Business, EmployeeServiceEntity Service,
        EmployeeQueuePolicy? Policy, IReadOnlyCollection<EmployeeSchedule> Schedules, IReadOnlyCollection<AvailabilityException> Exceptions);
    private sealed record WaitEstimate(int People, int Minutes);
    private enum StaffQueueAction { Start, Complete, Recall, NoShow, Return }
    private sealed class NoOpPushNotificationGateway : IUserPushNotificationGateway
    {
        public static NoOpPushNotificationGateway Instance { get; } = new();
        public Task SendAsync(UserPushNotification notification, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}

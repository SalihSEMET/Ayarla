using Ayarla.Application.DTOs.Appointment;
using Ayarla.Application.DTOs.Dashboard;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces.Notifications;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Application.Models.Auditing;
using Ayarla.Application.Models.Notifications;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ayarla.Infrastructure.Services;

public sealed class AppointmentLifecycleManager : IAppointmentLifecycleManager
{
    private readonly AppDbContext _context;
    private readonly AppointmentLifecycleOptions _lifecycleOptions;
    private readonly AppointmentNoShowOptions _noShowOptions;
    private readonly IAppointmentReminderScheduleService _reminderScheduleService;
    private readonly IUserPushNotificationGateway _pushNotifications;
    private readonly ISecurityAuditWriter _auditWriter;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AppointmentLifecycleManager> _logger;

    public AppointmentLifecycleManager(
        AppDbContext context,
        AppointmentLifecycleOptions lifecycleOptions,
        AppointmentNoShowOptions noShowOptions,
        IAppointmentReminderScheduleService reminderScheduleService,
        IUserPushNotificationGateway pushNotifications,
        ISecurityAuditWriter auditWriter,
        TimeProvider timeProvider,
        ILogger<AppointmentLifecycleManager> logger)
    {
        _context = context;
        _lifecycleOptions = lifecycleOptions;
        _noShowOptions = noShowOptions;
        _reminderScheduleService = reminderScheduleService;
        _pushNotifications = pushNotifications;
        _auditWriter = auditWriter;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<TenantAppointmentDto> TransitionAsync(
        Guid actorUserId,
        bool isOwner,
        Guid appointmentId,
        AppointmentLifecycleTransitionDto request,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == Guid.Empty || appointmentId == Guid.Empty)
        {
            throw new RequestValidationException(
                "Actor and appointment identifiers are required.");
        }

        ArgumentNullException.ThrowIfNull(request);
        if (!Enum.IsDefined(request.Action))
        {
            throw new RequestValidationException("Appointment lifecycle action is invalid.");
        }

        var reasonNote = ValidateAndNormalizeReason(request);
        var tenantId = EnsureTenantContext();
        var appointment = await _context.Appointments
            .IgnoreQueryFilters()
            .Include(item => item.Customer)
            .Include(item => item.Employee)
                .ThenInclude(employee => employee.User)
            .Include(item => item.EmployeeService)
            .SingleOrDefaultAsync(
                item =>
                    item.Id == appointmentId &&
                    item.TenantId == tenantId &&
                    item.IsActive,
                cancellationToken)
            ?? throw new ResourceNotFoundException("Appointment not found.");
        var mayReadPrice = true; // Existing owner/assigned-employee access is unchanged.
        if (!isOwner && appointment.Employee.UserId != actorUserId)
        {
            // Delegated calendar managers/receptionists may act across the selected tenant;
            // this is checked in the database, never trusted from a client-supplied role.
            try
            {
                var access = await BusinessOperationsAccess.RequireAsync(_context, actorUserId, BusinessPermission.ManageCalendar, cancellationToken);
                mayReadPrice = (access.Permissions & BusinessPermission.ViewFinance) != 0;
            }
            catch (ForbiddenException)
            {
                await PersistRejectedTransitionAuditAsync(
                    tenantId,
                    actorUserId,
                    appointment.Id,
                    "employee_assignment_mismatch",
                    "Appointment lifecycle access was rejected because the employee is not assigned to the appointment.");
                throw new ForbiddenException("Employees can manage only their assigned appointments.");
            }
        }

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var allowedActions = AppointmentLifecyclePolicy.GetStaffAllowedActions(
            appointment,
            nowUtc,
            _noShowOptions);
        if (!allowedActions.Contains(request.Action))
        {
            await PersistRejectedTransitionAuditAsync(
                tenantId,
                actorUserId,
                appointment.Id,
                "lifecycle_policy_rejected",
                "Appointment lifecycle action was rejected by the current state or temporal policy.");
            throw new ConflictException(
                appointment.Status == AppointmentStatus.Pending &&
                nowUtc >= appointment.ApprovalDeadlineAtUtc
                    ? "The appointment approval deadline has passed."
                    : $"Action {request.Action} is not currently allowed for this appointment.");
        }

        var statusReason = ResolveStatusReason(request.Action);
        try
        {
            var history = appointment.TransitionTo(
                request.Action,
                isOwner ? AppointmentActorType.BusinessOwner : AppointmentActorType.Employee,
                actorUserId,
                statusReason,
                reasonNote,
                nowUtc);
            _context.AppointmentStatusHistories.Add(history);
        }
        catch (ArgumentException exception)
        {
            await PersistRejectedTransitionAuditAsync(
                tenantId,
                actorUserId,
                appointment.Id,
                "lifecycle_domain_validation_rejected",
                "Appointment lifecycle action was rejected by domain validation.");
            throw new RequestValidationException(exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            await PersistRejectedTransitionAuditAsync(
                tenantId,
                actorUserId,
                appointment.Id,
                "lifecycle_domain_transition_rejected",
                "Appointment lifecycle action was rejected as an invalid domain transition.");
            throw new ConflictException(exception.Message, exception);
        }

        IReadOnlyList<Guid> reminderIds = [];
        if (request.Action == AppointmentLifecycleAction.Approve)
        {
            reminderIds = await _context.AppointmentReminders
                .Where(reminder =>
                    reminder.AppointmentId == appointment.Id &&
                    reminder.Status != ReminderDeliveryStatus.Delivered &&
                    reminder.Status != ReminderDeliveryStatus.Suppressed)
                .Select(reminder => reminder.Id)
                .ToListAsync(cancellationToken);
        }
        else if (appointment.Status is AppointmentStatus.Canceled or AppointmentStatus.NoShow)
        {
            var reminders = await _context.AppointmentReminders
                .Where(reminder =>
                    reminder.AppointmentId == appointment.Id &&
                    reminder.Status != ReminderDeliveryStatus.Delivered &&
                    reminder.Status != ReminderDeliveryStatus.Suppressed)
                .ToListAsync(cancellationToken);
            foreach (var reminder in reminders)
            {
                reminder.Suppress(nowUtc);
            }
        }

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            await PersistRejectedTransitionAuditAsync(
                tenantId,
                actorUserId,
                appointment.Id,
                "lifecycle_concurrency_conflict",
                "Appointment lifecycle action was rejected because the appointment changed concurrently.");
            throw new ConflictException(
                "The appointment changed while the lifecycle action was being applied. Reload it and try again.",
                exception);
        }
        if (request.Action == AppointmentLifecycleAction.Approve)
        {
            await _reminderScheduleService.TryScheduleAsync(reminderIds, cancellationToken);
            await NotifyCustomerBestEffortAsync(
                appointment,
                "Randevun onaylandı",
                "Randevun işletme tarafından onaylandı.",
                "appointment-approved",
                cancellationToken);
        }
        else if (request.Action == AppointmentLifecycleAction.Reject)
        {
            await NotifyCustomerBestEffortAsync(
                appointment,
                "Randevu talebin reddedildi",
                reasonNote!,
                "appointment-rejected",
                cancellationToken);
        }

        var response = AppointmentLifecyclePolicy.ToStaffDto(
            appointment,
            _timeProvider.GetUtcNow().UtcDateTime,
            _lifecycleOptions,
            _noShowOptions,
            await _context.Businesses.Where(business => business.TenantId == tenantId)
                .Select(business => business.TimeZoneId).SingleAsync(cancellationToken));
        if (!mayReadPrice) response.TotalPrice = null;
        return response;
    }

    private async Task NotifyCustomerBestEffortAsync(
        Ayarla.Domain.Entities.Tenant.Appointment appointment,
        string title,
        string body,
        string notificationType,
        CancellationToken cancellationToken)
    {
        try
        {
            var business = await _context.Businesses
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(item => item.TenantId == appointment.TenantId)
                .Select(item => new { item.Id, item.Name })
                .SingleAsync(cancellationToken);
            await _pushNotifications.SendAsync(
                new UserPushNotification(
                    appointment.CustomerId,
                    title,
                    $"{business.Name} · {body}",
                    new Dictionary<string, string>
                    {
                        ["type"] = notificationType,
                        ["appointmentId"] = appointment.Id.ToString(),
                        ["businessId"] = business.Id.ToString(),
                        ["url"] = "/customer/appointments"
                    },
                    $"{notificationType}-{appointment.Id:N}"),
                cancellationToken);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "Appointment lifecycle notification {NotificationType} failed for appointment {AppointmentId}.",
                notificationType,
                appointment.Id);
        }
    }

    private async Task PersistRejectedTransitionAuditAsync(
        Guid tenantId,
        Guid actorUserId,
        Guid appointmentId,
        string reasonCode,
        string summary)
    {
        _context.ChangeTracker.Clear();
        await _auditWriter.WriteAsync(
            new SecurityAuditWriteRequest(
                tenantId,
                SecurityAuditEventType.AppointmentLifecycleTransitionRejected,
                actorUserId,
                "Appointment",
                appointmentId,
                reasonCode,
                summary,
                _timeProvider.GetUtcNow().UtcDateTime),
            CancellationToken.None);
    }

    private static string? ValidateAndNormalizeReason(
        AppointmentLifecycleTransitionDto request)
    {
        var reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
        var requiresReason = request.Action is
            AppointmentLifecycleAction.Reject or
            AppointmentLifecycleAction.Cancel or
            AppointmentLifecycleAction.MarkNoShow;
        if (requiresReason && (reason is null || reason.Length is < 3 or > 500))
        {
            throw new RequestValidationException(
                "This action requires a reason containing between 3 and 500 characters.");
        }

        if (!requiresReason && reason is not null)
        {
            throw new RequestValidationException(
                "This appointment lifecycle action does not accept a reason.");
        }

        return reason;
    }

    private static AppointmentStatusReason ResolveStatusReason(
        AppointmentLifecycleAction action) => action switch
    {
        AppointmentLifecycleAction.Approve => AppointmentStatusReason.Approved,
        AppointmentLifecycleAction.Reject => AppointmentStatusReason.RejectedByBusiness,
        AppointmentLifecycleAction.CheckIn => AppointmentStatusReason.CheckedIn,
        AppointmentLifecycleAction.StartService => AppointmentStatusReason.ServiceStarted,
        AppointmentLifecycleAction.Complete => AppointmentStatusReason.ServiceCompleted,
        AppointmentLifecycleAction.Cancel => AppointmentStatusReason.CanceledByBusiness,
        AppointmentLifecycleAction.MarkNoShow => AppointmentStatusReason.ManualNoShow,
        _ => throw new RequestValidationException("Appointment lifecycle action is invalid.")
    };

    private Guid EnsureTenantContext()
    {
        return _context.TenantId ?? throw new ForbiddenException(
            "A tenant context is required for appointment lifecycle operations.");
    }
}

using System.Text.Json;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Persistence.Contexts;

public partial class AppDbContext
{
    // Notifications are projected before the same SaveChanges, never after commit.
    // Unique source keys also make a retried SaveChanges on this context idempotent.
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        if (ChangeTracker.Entries<TrustAuditEvent>().Any(x => x.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Trust audit records are append-only.");
        var histories = ChangeTracker.Entries<AppointmentStatusHistory>()
            .Where(x => x.State == EntityState.Added).Select(x => x.Entity).ToArray();
        var calls = ChangeTracker.Entries<QueueEntry>().Where(x => x.Entity.CalledAtUtc.HasValue &&
            (x.State == EntityState.Added || (x.State == EntityState.Modified && x.Property(y => y.CalledAtUtc).IsModified)))
            .Select(x => x.Entity).ToArray();
        var messages = ChangeTracker.Entries<ChatMessage>().Where(x => x.State == EntityState.Added).Select(x => x.Entity).ToArray();
        var moved = ChangeTracker.Entries<Appointment>().Where(x => x.State == EntityState.Modified &&
            x.Property(y => y.StartAtUtc).IsModified).Select(x => x.Entity).ToArray();

        foreach (var history in histories)
        {
            if (history.Reason is AppointmentStatusReason.LegacyImport or AppointmentStatusReason.Rescheduled) continue;
            var appointment = Appointments.Local.FirstOrDefault(x => x.Id == history.AppointmentId) ??
                await Appointments.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == history.AppointmentId, cancellationToken);
            var business = Businesses.Local.FirstOrDefault(x => x.TenantId == appointment.TenantId) ??
                await Businesses.AsNoTracking().FirstOrDefaultAsync(x => x.TenantId == appointment.TenantId, cancellationToken);
            if (business is null) continue; // Non-live/imported aggregates have no active business audience.
            var employee = Employees.Local.FirstOrDefault(x => x.Id == appointment.EmployeeId) ??
                await Employees.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.IsActive && x.Id == appointment.EmployeeId && x.TenantId == appointment.TenantId, cancellationToken);
            var key = history.Reason switch
            {
                AppointmentStatusReason.Created => $"appointment-created-{appointment.Id:N}",
                AppointmentStatusReason.Approved => appointment.LastRescheduleRequestId.HasValue
                    ? $"appointment-approved-{appointment.Id:N}-{appointment.LastRescheduleRequestId:N}"
                    : $"appointment-approved-{appointment.Id:N}",
                AppointmentStatusReason.RejectedByBusiness => $"appointment-rejected-{appointment.Id:N}",
                AppointmentStatusReason.ApprovalExpired => $"appointment-expired-{appointment.Id:N}",
                AppointmentStatusReason.ManualNoShow or AppointmentStatusReason.AutomaticNoShow => $"appointment-no-show-{appointment.Id:N}",
                _ => $"appointment-status-{history.Id:N}"
            };
            var title = history.Reason switch
            {
                AppointmentStatusReason.Created => "Yeni randevu talebi",
                AppointmentStatusReason.Approved => "Randevun onaylandı",
                AppointmentStatusReason.RejectedByBusiness => "Randevu talebin reddedildi",
                AppointmentStatusReason.ApprovalExpired => "Randevu onay süresi doldu",
                AppointmentStatusReason.ManualNoShow or AppointmentStatusReason.AutomaticNoShow => "Randevuya gelinmedi olarak işaretlendi",
                AppointmentStatusReason.CanceledByCustomer or AppointmentStatusReason.CanceledByBusiness => "Randevu iptal edildi",
                _ => "Randevu durumu güncellendi"
            };
            var data = JsonSerializer.Serialize(new { appointmentId = appointment.Id, businessId = business.Id });
            if (history.Reason != AppointmentStatusReason.Created)
                await EnqueueNotificationAsync(appointment.CustomerId, appointment.TenantId, history.ActorUserId, "appointments",
                    "appointment-status", title, $"{business.Name}: randevu durumun güncellendi.", "/customer/appointments", key, data, history.ChangedAtUtc, null, cancellationToken);
            if (history.Reason is AppointmentStatusReason.Created or AppointmentStatusReason.CanceledByCustomer)
            {
                await EnqueueNotificationAsync(business.OwnerId, appointment.TenantId, history.ActorUserId, "appointments",
                    "appointment-request", title, $"{business.Name}: randevu talebi güncellendi.", "/owner", key, data, history.ChangedAtUtc, null, cancellationToken);
                if (employee is not null && employee.UserId != business.OwnerId)
                    await EnqueueNotificationAsync(employee.UserId, appointment.TenantId, history.ActorUserId, "appointments",
                        "appointment-request", title, "Sana atanan randevu talebi güncellendi.", "/employee", key, data, history.ChangedAtUtc, null, cancellationToken);
            }
        }
        foreach (var appointment in moved)
        {
            await EnqueueNotificationAsync(appointment.CustomerId, appointment.TenantId, null, "appointments", "appointment-rescheduled",
                "Randevu saatin değişti", "Randevu saatinin güncel halini randevularından kontrol et.", "/customer/appointments",
                $"appointment-rescheduled-{appointment.Id:N}-{appointment.LastRescheduleRequestId:N}",
                JsonSerializer.Serialize(new { appointmentId = appointment.Id }), appointment.UpdatedAt ?? DateTime.UtcNow, null, cancellationToken);
            var owner = await Businesses.AsNoTracking().Where(x => x.TenantId == appointment.TenantId).Select(x => x.OwnerId).SingleAsync(cancellationToken);
            var employeeUser = await Employees.IgnoreQueryFilters().AsNoTracking().Where(x => x.TenantId == appointment.TenantId && x.Id == appointment.EmployeeId)
                .Select(x => x.UserId).SingleAsync(cancellationToken);
            foreach (var recipient in new[] { owner, employeeUser }.Distinct().Where(x => x != appointment.CustomerId))
                await EnqueueNotificationAsync(recipient, appointment.TenantId, null, "appointments", "appointment-rescheduled",
                    "Randevu saati değişti", "Güncel randevu saatini takvimden kontrol et.", recipient == owner ? "/owner/calendar" : "/employee",
                    $"appointment-rescheduled-{appointment.Id:N}-{appointment.LastRescheduleRequestId:N}",
                    JsonSerializer.Serialize(new { appointmentId = appointment.Id }), appointment.UpdatedAt ?? DateTime.UtcNow, null, cancellationToken);
        }
        foreach (var call in calls)
            await EnqueueNotificationAsync(call.CustomerId, call.TenantId, null, "queue", "queue-called", "Sıran geldi",
                $"{call.QueueNumber} numaralı sıran çağrıldı. İşletmeye başvur.", "/customer/appointments",
                $"queue-called-{call.Id:N}-{call.CalledAtUtc!.Value.Ticks}",
                JsonSerializer.Serialize(new { queueEntryId = call.Id }), call.CalledAtUtc.Value, null, cancellationToken);
        foreach (var message in messages)
        {
            var conversation = Conversations.Local.FirstOrDefault(x => x.Id == message.ConversationId) ??
                await Conversations.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == message.ConversationId && x.TenantId == message.TenantId, cancellationToken);
            var recipients = new List<(Guid UserId, string Url)>();
            if (message.SenderId == conversation.CustomerId)
            {
                var staff = await UserRoleAssignments.AsNoTracking().Where(x => x.TenantId == message.TenantId &&
                    (x.Role == UserRole.BusinessOwner || x.Role == UserRole.Employee)).ToListAsync(cancellationToken);
                staff.AddRange(UserRoleAssignments.Local.Where(x => x.IsActive && x.TenantId == message.TenantId &&
                    (x.Role == UserRole.BusinessOwner || x.Role == UserRole.Employee)));
                recipients.AddRange(staff.Select(x => (x.UserId, x.Role == UserRole.BusinessOwner ? "/owner/messages" : "/employee/messages")));
            }
            else recipients.Add((conversation.CustomerId, "/customer/messages"));
            foreach (var recipient in recipients.DistinctBy(x => x.UserId).Where(x => x.UserId != message.SenderId))
                await EnqueueNotificationAsync(recipient.UserId, message.TenantId, message.SenderId, "chat", "chat-message",
                    "Yeni mesaj", "Yeni bir sohbet mesajın var.", recipient.Url, $"chat-message-{message.Id:N}",
                    JsonSerializer.Serialize(new { conversationId = message.ConversationId }), message.SentAtUtc, message.ConversationId, cancellationToken);
        }
        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        SaveChangesAsync(acceptAllChangesOnSuccess).GetAwaiter().GetResult();

    public async Task EnqueueNotificationAsync(Guid recipient, Guid? tenantId, Guid? actor, string category, string type,
        string title, string body, string url, string key, string dataJson, DateTime occurredAtUtc, Guid? conversationId,
        CancellationToken cancellationToken)
    {
        if (recipient == Guid.Empty || key.Length is < 1 or > 200 || title.Length > 150 || body.Length > 500 || dataJson.Length > 4000)
            throw new ArgumentException("Invalid notification envelope.");
        if (UserNotifications.Local.Any(x => x.RecipientUserId == recipient && x.IdempotencyKey == key) ||
            await UserNotifications.AnyAsync(x => x.RecipientUserId == recipient && x.IdempotencyKey == key, cancellationToken)) return;
        var notification = new UserNotification
        {
            RecipientUserId = recipient, TenantId = tenantId, ActorUserId = actor, Category = category, Type = type,
            Title = title, Body = body, TargetUrl = url, IdempotencyKey = key, DataJson = dataJson,
            OccurredAtUtc = occurredAtUtc, ConversationId = conversationId
        };
        UserNotifications.Add(notification);
        foreach (var channel in new[] { NotificationChannel.Realtime, NotificationChannel.Expo })
            NotificationOutbox.Add(new NotificationOutbox { Notification = notification, NotificationId = notification.Id,
                Channel = channel, NextAttemptAtUtc = occurredAtUtc });
    }
}

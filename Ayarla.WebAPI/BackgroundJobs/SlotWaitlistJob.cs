using System.Text.Json;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Hangfire;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.WebAPI.BackgroundJobs;

public sealed class SlotWaitlistJob(AppDbContext db, IAppointmentManager appointments, TimeProvider clock)
{
    [DisableConcurrentExecution(300)]
    public async Task ProcessAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        await db.SlotWaitlistEntries.Where(x => x.Status == 1 && x.ExpiresAtUtc <= now)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, 4), ct);
        // Rotate checked records so the oldest 100 full days cannot starve later subscriptions.
        var rows = await db.SlotWaitlistEntries.AsNoTracking().Where(x => x.Status == 1 && x.ExpiresAtUtc > now)
            .OrderBy(x => x.UpdatedAt ?? x.CreatedAt).Take(100).ToListAsync(ct);
        foreach (var row in rows)
        {
            ct.ThrowIfCancellationRequested();
            var eligible = await db.UserRoleAssignments.AnyAsync(x => x.UserId == row.CustomerId && x.Role == UserRole.Customer && x.TenantId == null && x.User.IsActive && !x.User.IsTrustSuspended, ct) &&
                await db.Businesses.AnyAsync(x => x.Id == row.BusinessId && x.VerificationStatus == BusinessVerificationStatus.Verified &&
                    x.Owner.IsActive && !x.Owner.IsTrustSuspended && x.Tenant.IsActive, ct);
            var available = false;
            if (eligible)
            {
                try { available = (await appointments.GetAvailableTimeSlotsAsync(row.BusinessId, row.EmployeeId, row.ServiceId, row.Date)).Count > 0; }
                catch (ResourceNotFoundException) { eligible = false; }
                catch (RequestValidationException) { eligible = false; }
            }
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var status = !eligible ? 4 : available ? 2 : 1;
            var updated = await db.SlotWaitlistEntries.Where(x => x.Id == row.Id && x.Status == 1 && x.RowVersion == row.RowVersion)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, status).SetProperty(x => x.UpdatedAt, now)
                    .SetProperty(x => x.NotifiedAtUtc, available ? now : (DateTime?)null), ct);
            if (updated == 1 && available)
            {
                var url = $"/customer/business/{row.BusinessId}/book?employeeId={row.EmployeeId}&serviceId={row.ServiceId}&date={row.Date:yyyy-MM-dd}";
                await db.EnqueueNotificationAsync(row.CustomerId, row.TenantId, null, "appointments", "slot-available",
                    "Beklediğin tarihte yer açıldı", "Uygun saatleri şimdi kontrol edebilirsin. Bu bildirim bir rezervasyon değildir; saat dolmuş olabilir.",
                    url, $"waitlist-{row.Id:N}", JsonSerializer.Serialize(new { type = "slot-available", url }), now, null, ct);
                await db.SaveChangesAsync(ct);
            }
            await tx.CommitAsync(ct); db.ChangeTracker.Clear();
        }
    }
}

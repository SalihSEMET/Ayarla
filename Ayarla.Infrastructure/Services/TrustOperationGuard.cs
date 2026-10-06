using Ayarla.Application.Exceptions;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

internal static class TrustOperationGuard
{
    // Requires a transaction. Common order: sorted user rows -> business -> employee/conversation.
    public static async Task LockUsersAsync(AppDbContext context, params Guid[] ids)
    {
        foreach (var id in ids.Distinct().Order())
            if (await context.Users.IgnoreQueryFilters().Where(x => x.Id == id)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.SecurityRevision, x => x.SecurityRevision)) != 1)
                throw new ResourceNotFoundException("User not found.");
    }

    public static Task<bool> IsBlockedAsync(AppDbContext context, Guid first, Guid second) =>
        context.UserBlocks.AnyAsync(x => x.IsActive &&
            ((x.BlockerId == first && x.BlockedId == second) || (x.BlockerId == second && x.BlockedId == first)));

    public static async Task EnsureNotBlockedAsync(AppDbContext context, Guid first, Guid second)
    {
        if (await IsBlockedAsync(context, first, second))
            throw new ForbiddenException("Bu kullanıcıyla yeni iletişim veya değerlendirme engellenmiştir.");
    }

    public static void Audit(AppDbContext context, Guid actor, Guid? tenant, Guid target, string action,
        string reason, DateTime now) => context.TrustAuditEvents.Add(new TrustAuditEvent
        { ActorUserId = actor, TenantId = tenant, TargetId = target, Action = action, Reason = reason, CreatedAt = now });

    public static string Reason(string value) => !string.IsNullOrWhiteSpace(value) && value.Trim().Length is >= 5 and <= 1000
        ? value.Trim() : throw new RequestValidationException("En az 5, en fazla 1000 karakter açıklama gir.");
}

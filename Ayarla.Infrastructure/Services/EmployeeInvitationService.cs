using System.Security.Cryptography;
using System.Text;
using Ayarla.Application.DTOs.Employee;
using Ayarla.Application.DTOs.Trust;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public sealed class EmployeeInvitationService(AppDbContext context, TimeProvider time, IAccountEmailQueue email)
{
    public async Task<Guid> CreateAsync(Guid actor, CreateEmployeeDto request)
    {
        var tenant = context.TenantId ?? throw new ForbiddenException("İşletme erişimi gerekli.");
        var recipient = await context.Users.AsNoTracking().SingleOrDefaultAsync(x =>
            x.NormalizedEmail == request.Email.Trim().ToUpperInvariant())
            ?? throw new RequestValidationException("Davet için çalışanın önce Ayarla hesabı oluşturması gerekir.");
        if (recipient.Id == actor) throw new RequestValidationException("Kendine çalışan daveti gönderemezsin.");
        await using var tx = await context.Database.BeginTransactionAsync();
        await TrustOperationGuard.LockUsersAsync(context, recipient.Id, actor);
        await BusinessBookingLock.AcquireByTenantAsync(context, tenant);
        await EnsureOwnerAsync(actor, tenant);
        if (!await context.Users.AnyAsync(x => x.Id == recipient.Id && !x.IsTrustSuspended)) throw new ConflictException("Alıcı hesabı davete açık değil.");
        if (await context.Employees.IgnoreQueryFilters().AnyAsync(x => x.TenantId == tenant && x.UserId == recipient.Id))
            throw new ConflictException("Bu kullanıcı için çalışan kaydı zaten var.");
        var now = time.GetUtcNow().UtcDateTime;
        var pending = await context.EmployeeInvitations.SingleOrDefaultAsync(x => x.TenantId == tenant && x.RecipientId == recipient.Id && x.Status == "Pending");
        if (pending is not null)
        {
            await context.Entry(pending).ReloadAsync();
            if (pending.Status != "Pending") throw new ConflictException("Davet durumu değişti; yeniden yükle.");
            if (pending.ExpiresAtUtc > now) throw new ConflictException("Bu kullanıcıya ait aktif davet var.");
            pending.Status = "Expired"; pending.ConsumedAtUtc = now;
            await context.SaveChangesAsync();
        }
        var title = request.Title.Trim();
        if (title.Length is < 2 or > 150) throw new RequestValidationException("Unvan 2–150 karakter olmalı.");
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var invitation = new EmployeeInvitation { TenantId = tenant, RecipientId = recipient.Id,
            InviterId = actor, Title = title, TokenHash = Hash(token), ExpiresAtUtc = now.AddDays(1), CreatedAt = now };
        context.EmployeeInvitations.Add(invitation);
        email.Enqueue(recipient.Email, "employee-invitation", token);
        TrustOperationGuard.Audit(context, actor, tenant, invitation.Id, "invitation.created", "Owner requested employee consent.", now);
        await context.SaveChangesAsync(); await tx.CommitAsync();
        return invitation.Id;
    }

    public async Task<IReadOnlyList<EmployeeInvitationDto>> ListAsync(Guid actor, bool owner, string? token = null)
    {
        if (owner) await EnsureOwnerAsync(actor, context.TenantId ?? Guid.Empty);
        var hash = token is null ? null : Hash(token);
        return await context.EmployeeInvitations.AsNoTracking()
            .Where(x => owner ? x.TenantId == context.TenantId : x.RecipientId == actor)
            .Where(x => owner || hash == null || x.TokenHash == hash)
            .OrderByDescending(x => x.CreatedAt).Take(100)
            .Join(context.Businesses, x => x.TenantId, b => b.TenantId,
                (x, b) => new EmployeeInvitationDto(x.Id, b.Name, x.Title, x.Status, x.ExpiresAtUtc, x.RecipientId)).ToListAsync();
    }

    public async Task DecideAsync(Guid actor, Guid id, InvitationDecisionDto request)
    {
        var snapshot = await context.EmployeeInvitations.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.RecipientId == actor)
            ?? throw new ResourceNotFoundException("Davet bulunamadı.");
        await using var tx = await context.Database.BeginTransactionAsync();
        await TrustOperationGuard.LockUsersAsync(context, actor, snapshot.InviterId);
        await BusinessBookingLock.AcquireByTenantAsync(context, snapshot.TenantId);
        var user = await context.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == actor)
            ?? throw new ForbiddenException("Aktif hesap gerekli.");
        if (user.IsTrustSuspended) throw new ForbiddenException("Askıya alınan hesap davet yanıtlayamaz.");
        if (user.EmailVerifiedAtUtc is null) throw new ForbiddenException("Daveti yanıtlamadan önce e-posta adresini doğrula.");
        var invitation = await context.EmployeeInvitations.SingleAsync(x => x.Id == id && x.RecipientId == actor);
        await context.Entry(invitation).ReloadAsync();
        await EnsureOwnerAsync(invitation.InviterId, invitation.TenantId);
        var now = time.GetUtcNow().UtcDateTime;
        if (invitation.Status != "Pending" || invitation.ConsumedAtUtc is not null || invitation.ExpiresAtUtc <= now)
            throw new ConflictException("Davet kullanılmış, iptal edilmiş veya süresi dolmuş.");
        // Inbox consent is authenticated and recipient-bound; an emailed link also checks its secret.
        if (request.Token is not null && !CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(invitation.TokenHash), Encoding.ASCII.GetBytes(Hash(request.Token))))
            throw new RequestValidationException("Davet bağlantısı geçersiz.");
        if (request.Accept)
        {
            if (await context.Employees.IgnoreQueryFilters().AnyAsync(x => x.TenantId == invitation.TenantId && x.UserId == actor) ||
                await context.UserRoleAssignments.IgnoreQueryFilters().AnyAsync(x => x.UserId == actor && x.TenantId == invitation.TenantId))
                throw new ConflictException("İşletme üyeliği zaten mevcut.");
            context.Employees.Add(Employee.Create(invitation.TenantId, actor, invitation.Title));
            context.UserRoleAssignments.Add(UserRoleAssignment.Create(actor, UserRole.Employee, invitation.TenantId));
        }
        invitation.Status = request.Accept ? "Accepted" : "Rejected"; invitation.ConsumedAtUtc = now;
        TrustOperationGuard.Audit(context, actor, invitation.TenantId, id,
            request.Accept ? "invitation.accepted" : "invitation.rejected", "Recipient explicitly responded in authenticated account.", now);
        await context.SaveChangesAsync(); await tx.CommitAsync();
    }

    public async Task ManageAsync(Guid actor, Guid id, string reason, bool renew)
    {
        reason = TrustOperationGuard.Reason(reason);
        var tenant = context.TenantId ?? throw new ForbiddenException("İşletme erişimi gerekli.");
        var snapshot = await context.EmployeeInvitations.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenant)
            ?? throw new ResourceNotFoundException("Davet bulunamadı.");
        await using var tx = await context.Database.BeginTransactionAsync();
        await TrustOperationGuard.LockUsersAsync(context, snapshot.RecipientId, actor);
        await BusinessBookingLock.AcquireByTenantAsync(context, tenant);
        await EnsureOwnerAsync(actor, tenant);
        var invitation = await context.EmployeeInvitations.SingleAsync(x => x.Id == id);
        await context.Entry(invitation).ReloadAsync();
        if (invitation.Status != "Pending") throw new ConflictException("Yalnız bekleyen davet değiştirilebilir.");
        var now = time.GetUtcNow().UtcDateTime;
        if (renew)
        {
            if (now < (invitation.UpdatedAt ?? invitation.CreatedAt).AddMinutes(2)) throw new ConflictException("Davet yenilemek için iki dakika bekle.");
            var recipient = await context.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == invitation.RecipientId && !x.IsTrustSuspended)
                ?? throw new ResourceNotFoundException("Aktif alıcı bulunamadı.");
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            invitation.TokenHash = Hash(token); invitation.ExpiresAtUtc = now.AddDays(1);
            email.Enqueue(recipient.Email, "employee-invitation", token);
        }
        else { invitation.Status = "Cancelled"; invitation.ConsumedAtUtc = now; }
        invitation.UpdatedAt = now;
        TrustOperationGuard.Audit(context, actor, tenant, id, renew ? "invitation.renewed" : "invitation.cancelled", reason, now);
        await context.SaveChangesAsync(); await tx.CommitAsync();
    }

    private async Task EnsureOwnerAsync(Guid actor, Guid tenant)
    {
        if (!await context.Users.AnyAsync(x => x.Id == actor && !x.IsTrustSuspended) ||
            !await context.Businesses.AnyAsync(x => x.TenantId == tenant && x.OwnerId == actor) ||
            !await context.UserRoleAssignments.AnyAsync(x => x.UserId == actor && x.TenantId == tenant && x.Role == UserRole.BusinessOwner))
            throw new ForbiddenException("İşletme sahibi erişimi gerekli.");
    }
    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}

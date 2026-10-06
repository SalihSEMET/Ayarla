using Ayarla.Application.DTOs.Trust;
using Ayarla.Application.Exceptions;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public sealed class BusinessTrustService(AppDbContext context, TimeProvider time)
{
    public async Task<BusinessTrustDto> GetOwnAsync(Guid actor)
    {
        var business = await context.Businesses.AsNoTracking().SingleOrDefaultAsync(x => x.OwnerId == actor && x.TenantId == context.TenantId)
            ?? throw new ResourceNotFoundException("İşletme bulunamadı.");
        return new(business.Id, business.VerificationStatus.ToString(), business.VerificationReason, business.VerificationAppeal);
    }

    public async Task SubmitAppealAsync(Guid actor, string reason)
    {
        reason = TrustOperationGuard.Reason(reason);
        var tenant = context.TenantId ?? throw new ForbiddenException("İşletme erişimi gerekli.");
        await using var tx = await context.Database.BeginTransactionAsync();
        await TrustOperationGuard.LockUsersAsync(context, actor);
        if (!await context.Users.AnyAsync(x => x.Id == actor && !x.IsTrustSuspended))
            throw new ForbiddenException("Aktif işletme sahibi hesabı gerekli.");
        await BusinessBookingLock.AcquireByTenantAsync(context, tenant);
        var business = await context.Businesses.SingleOrDefaultAsync(x => x.TenantId == tenant && x.OwnerId == actor)
            ?? throw new ForbiddenException("İşletme sahibi erişimi gerekli.");
        await context.Entry(business).ReloadAsync();
        if (business.VerificationStatus is not (BusinessVerificationStatus.Rejected or BusinessVerificationStatus.Suspended))
            throw new ConflictException("Yalnız red veya askıya alma kararına itiraz edilebilir.");
        if (business.VerificationAppeal is not null) throw new ConflictException("İtirazın zaten inceleme bekliyor.");
        business.VerificationAppeal = reason;
        TrustOperationGuard.Audit(context, actor, tenant, business.Id, "business.appealed", reason, time.GetUtcNow().UtcDateTime);
        await context.SaveChangesAsync(); await tx.CommitAsync();
    }

    public async Task DecideAsync(Guid actor, Guid id, BusinessDecisionDto request)
    {
        var reason = TrustOperationGuard.Reason(request.Reason);
        if (!Enum.TryParse<BusinessVerificationStatus>(request.Status, out var status) ||
            status is not (BusinessVerificationStatus.Verified or BusinessVerificationStatus.Rejected or BusinessVerificationStatus.Suspended))
            throw new RequestValidationException("Geçersiz işletme kararı.");
        var evidence = request.Evidence?.Trim();
        if (status == BusinessVerificationStatus.Verified && (evidence?.Length is not (>= 5 and <= 1000)))
            throw new RequestValidationException("İşletmeyi onaylamak için GPS dışında bağımsız doğrulama kanıtını belirt.");
        var ownerId = await context.Businesses.AsNoTracking().Where(x => x.Id == id).Select(x => (Guid?)x.OwnerId).SingleOrDefaultAsync()
            ?? throw new ResourceNotFoundException("İşletme bulunamadı.");
        await using var tx = await context.Database.BeginTransactionAsync();
        await TrustOperationGuard.LockUsersAsync(context, actor, ownerId);
        await BusinessBookingLock.AcquireByIdAsync(context, id);
        await EnsureAdminAsync(actor);
        var business = await context.Businesses.SingleAsync(x => x.Id == id);
        // The locking UPDATE changes SQL rowversion; a previously tracked entity is stale.
        await context.Entry(business).ReloadAsync();
        if (status == BusinessVerificationStatus.Verified && !await context.Users.AnyAsync(x => x.Id == business.OwnerId &&
                x.EmailVerifiedAtUtc != null && x.ProtectedMfaSecret != null && !x.IsTrustSuspended))
            throw new ConflictException("Yayın onayından önce işletme sahibinin e-postasını ve MFA kurulumunu tamamlaması gerekir.");
        if (business.OwnerId == actor) throw new ForbiddenException("Kendi işletme başvurunu değerlendiremezsin.");
        if (business.VerificationStatus == status && business.VerificationAppeal is null)
            throw new ConflictException("İşletme zaten bu durumda.");
        var now = time.GetUtcNow().UtcDateTime;
        business.VerificationStatus = status; business.VerificationReason = reason;
        business.VerifiedBy = actor; business.VerificationChangedAtUtc = now;
        business.VerificationEvidence = evidence; business.VerificationAppeal = null;
        TrustOperationGuard.Audit(context, actor, business.TenantId, id, "business." + request.Status.ToLowerInvariant(), reason, now);
        await context.SaveChangesAsync(); await tx.CommitAsync();
    }

    private async Task EnsureAdminAsync(Guid actor)
    {
        if (!await context.Users.AnyAsync(x => x.Id == actor && !x.IsTrustSuspended) ||
            !await context.UserRoleAssignments.AnyAsync(x => x.UserId == actor && x.TenantId == null && x.Role == UserRole.SuperAdmin))
            throw new ForbiddenException("Platform yöneticisi erişimi gerekli.");
    }
}

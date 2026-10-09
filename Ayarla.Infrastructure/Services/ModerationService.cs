using Ayarla.Application.DTOs.Trust;
using Ayarla.Application.DTOs.Common;
using Ayarla.Application.Exceptions;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public sealed class ModerationService(AppDbContext context, TimeProvider time)
{
    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<Guid> ReportAsync(Guid actor, CreateReportDto request)
    {
        var reason = TrustOperationGuard.Reason(request.Reason);
        await using var tx = await context.Database.BeginTransactionAsync();
        await TrustOperationGuard.LockUsersAsync(context, actor);
        await EnsureOperationalActorAsync(actor);
        var target = await ResolveTargetAsync(request.TargetKind, request.TargetId);
        if (request.TargetKind == "ChatMessage" && !await CanReadChatAsync(actor, target.TenantId!.Value, target.CustomerId!.Value))
            throw new ForbiddenException("Bu mesajı şikâyet etme yetkin yok.");
        if (request.TargetKind == "Review" && !await context.Businesses.AnyAsync(x => x.TenantId == target.TenantId && x.VerificationStatus == BusinessVerificationStatus.Verified) &&
            !await context.Businesses.AnyAsync(x => x.TenantId == target.TenantId && x.OwnerId == actor) && target.UserId != actor)
            throw new ForbiddenException("Bu değerlendirmeyi şikâyet etme yetkin yok.");
        var existing = await context.ModerationReports.SingleOrDefaultAsync(x => x.ReporterId == actor && x.TargetKind == request.TargetKind && x.TargetId == request.TargetId);
        if (existing is not null) return existing.Id;
        var report = new ModerationReport { ReporterId = actor, TenantId = target.TenantId,
            TargetKind = request.TargetKind, TargetId = request.TargetId, Reason = reason, CreatedAt = Now };
        context.ModerationReports.Add(report);
        TrustOperationGuard.Audit(context, actor, target.TenantId, report.Id, "moderation.reported", reason, Now);
        await context.SaveChangesAsync(); await tx.CommitAsync();
        return report.Id;
    }

    public async Task<IReadOnlyList<ModerationReportDto>> ListAsync(Guid actor, bool admin)
        => (await ListCoreAsync(actor, admin, null, CancellationToken.None)).Items;

    public Task<CursorPageDto<ModerationReportDto>> ListPageAsync(Guid actor, bool admin,
        CursorPageRequestDto request, CancellationToken cancellationToken = default)
        => ListCoreAsync(actor, admin, request, cancellationToken);

    private async Task<CursorPageDto<ModerationReportDto>> ListCoreAsync(Guid actor, bool admin,
        CursorPageRequestDto? request, CancellationToken cancellationToken)
    {
        if (admin) await EnsureAdminAsync(actor);
        var scope = $"moderation:{actor}:{admin}";
        var cursor = request is null ? null : KeysetPagination.Decode(request, scope);
        var query = context.ModerationReports.AsNoTracking();
        if (!admin) query = query.Where(x => x.ReporterId == actor ||
            (x.TargetKind == "User" && x.TargetId == actor) ||
            (x.TargetKind == "Review" && context.Reviews.IgnoreQueryFilters().Any(r => r.Id == x.TargetId && r.CustomerId == actor)) ||
            (x.TargetKind == "ChatMessage" && context.ChatMessages.IgnoreQueryFilters().Any(m => m.Id == x.TargetId && m.SenderId == actor)));
        if (request is not null) query = KeysetPagination.Seek(query, cursor, x => x.CreatedAt);
        var rows = await query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Take(request is null ? 100 : request.PageSize + 1).ToListAsync(cancellationToken);
        var page = request is null ? new CursorPageDto<ModerationReport>(rows, null) :
            KeysetPagination.Page(rows, request, scope, x => x.CreatedAt, x => x.Id);
        var targets = await ResolvePageTargetsAsync(page.Items, admin, cancellationToken);
        var result = new List<ModerationReportDto>();
        foreach (var report in page.Items)
        {
            var target = targets.GetValueOrDefault((report.TargetKind, report.TargetId))
                ?? throw new ResourceNotFoundException("Hedef bulunamadı.");
            var canAppeal = report.Status == "Resolved" && report.AppealReason is null &&
                (report.Decision == "Dismiss" ? actor == report.ReporterId : actor == target.UserId);
            result.Add(new(report.Id, report.TargetKind, report.TargetId,
                // A sanctioned user sees the decision, not the reporter's identity or private narrative.
                admin || actor == report.ReporterId ? report.Reason : "İçerik veya hesap hakkında moderasyon kararı.",
                report.Status, report.Decision, report.DecisionReason, report.AppealReason,
                report.AppealDecisionReason, report.CreatedAt, canAppeal, admin ? target.Evidence : null));
        }
        return new(result, page.NextCursor);
    }

    // Only authorized page IDs enter these three bounded projections. Never resolve
    // all reports, and do not load private evidence for a non-admin list.
    private async Task<Dictionary<(string Kind, Guid Id), Target>> ResolvePageTargetsAsync(
        IReadOnlyList<ModerationReport> page, bool admin, CancellationToken cancellationToken)
    {
        var result = new Dictionary<(string, Guid), Target>();
        Guid[] Ids(string kind) => page.Where(r => r.TargetKind == kind).Select(r => r.TargetId).Distinct().ToArray();
        var users = Ids("User");
        if (users.Length > 0)
            foreach (var row in await context.Users.IgnoreQueryFilters().AsNoTracking().Where(x => users.Contains(x.Id))
                .Select(x => new { x.Id, Evidence = admin ? x.FirstName + " " + x.LastName : "" }).ToListAsync(cancellationToken))
                result.Add(("User", row.Id), new(row.Id, null, null, row.Evidence));
        var reviews = Ids("Review");
        if (reviews.Length > 0)
            foreach (var row in await context.Reviews.IgnoreQueryFilters().AsNoTracking().Where(x => reviews.Contains(x.Id))
                .Select(x => new { x.Id, x.CustomerId, x.TenantId, Evidence = admin ? x.Rating + " / 5: " + x.Comment : "" })
                .ToListAsync(cancellationToken))
                result.Add(("Review", row.Id), new(row.CustomerId, row.TenantId, row.CustomerId, row.Evidence));
        var messages = Ids("ChatMessage");
        if (messages.Length > 0)
            foreach (var row in await context.ChatMessages.IgnoreQueryFilters().AsNoTracking().Where(x => messages.Contains(x.Id))
                .Select(x => new { x.Id, x.SenderId, x.TenantId, x.Conversation.CustomerId, Evidence = admin ? x.Body : "" })
                .ToListAsync(cancellationToken))
                result.Add(("ChatMessage", row.Id), new(row.SenderId, row.TenantId, row.CustomerId, row.Evidence));
        return result;
    }

    public async Task AppealAsync(Guid actor, Guid id, string reason)
    {
        reason = TrustOperationGuard.Reason(reason);
        var snapshot = await context.ModerationReports.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id)
            ?? throw new ResourceNotFoundException("Şikâyet bulunamadı.");
        var target = await ResolveTargetAsync(snapshot.TargetKind, snapshot.TargetId, includeArchived: true);
        await using var tx = await context.Database.BeginTransactionAsync();
        // Match decision ordering: user -> business -> report, never report -> user.
        await TrustOperationGuard.LockUsersAsync(context, target.UserId);
        if (target.TenantId is { } tenant) await BusinessBookingLock.AcquireByTenantAsync(context, tenant);
        await context.ModerationReports.Where(x => x.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.UpdatedAt, x => x.UpdatedAt));
        var report = await context.ModerationReports.SingleOrDefaultAsync(x => x.Id == id)
            ?? throw new ResourceNotFoundException("Şikâyet bulunamadı.");
        await context.Entry(report).ReloadAsync();
        if (report.Status != "Resolved" || report.AppealReason is not null) throw new ConflictException("Bu karara yeni itiraz gönderilemez.");
        if ((report.Decision == "Dismiss" ? report.ReporterId : target.UserId) != actor)
            throw new ForbiddenException("Bu karara itiraz etme yetkin yok.");
        report.AppealReason = reason; report.AppellantId = actor; report.Status = "Appealed";
        TrustOperationGuard.Audit(context, actor, report.TenantId, id, "moderation.appealed", reason, Now);
        await context.SaveChangesAsync(); await tx.CommitAsync();
    }

    public async Task DecideAsync(Guid actor, Guid id, ModerationDecisionDto request, bool appeal)
    {
        var reason = TrustOperationGuard.Reason(request.Reason);
        var snapshot = await context.ModerationReports.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id)
            ?? throw new ResourceNotFoundException("Şikâyet bulunamadı.");
        var target = await ResolveTargetAsync(snapshot.TargetKind, snapshot.TargetId, includeArchived: true);
        if (actor == target.UserId || actor == snapshot.ReporterId || actor == snapshot.AppellantId)
            throw new ForbiddenException("Kendi taraf olduğun şikâyeti değerlendiremezsin.");
        await using var tx = await context.Database.BeginTransactionAsync();
        await TrustOperationGuard.LockUsersAsync(context, actor, target.UserId);
        if (target.TenantId is { } tenant) await BusinessBookingLock.AcquireByTenantAsync(context, tenant);
        await EnsureAdminAsync(actor);
        await context.ModerationReports.Where(x => x.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.UpdatedAt, x => x.UpdatedAt));
        var report = await context.ModerationReports.SingleAsync(x => x.Id == id);
        await context.Entry(report).ReloadAsync();
        if (report.Status != (appeal ? "Appealed" : "Open")) throw new ConflictException("Şikâyet durumu değişti; yeniden yükle.");
        if (appeal)
        {
            if (request.Action is not ("Restore" or "Uphold")) throw new RequestValidationException("İtiraz kararı Restore veya Uphold olmalı.");
            if (request.Action == "Restore" && report.EnforcementActive) await ApplyEnforcementAsync(report, target, false);
            report.AppealDecision = request.Action; report.AppealDecisionReason = reason;
            report.Status = request.Action == "Restore" && report.Decision == "Dismiss" ? "Open" : "Closed";
        }
        else
        {
            var validAction = report.TargetKind == "User" ? "Suspend" : "Hide";
            if (request.Action != "Dismiss" && request.Action != validAction) throw new RequestValidationException("Bu hedef için geçersiz karar.");
            if (request.Action != "Dismiss") await ApplyEnforcementAsync(report, target, true);
            report.Decision = request.Action; report.DecisionReason = reason; report.Status = "Resolved";
        }
        report.DecidedBy = actor; report.DecidedAtUtc = Now;
        TrustOperationGuard.Audit(context, actor, report.TenantId, id,
            (appeal ? "moderation.appeal-decided." : "moderation.decided.") + request.Action.ToLowerInvariant(), reason, Now);
        await context.SaveChangesAsync(); await tx.CommitAsync();
    }

    private async Task ApplyEnforcementAsync(ModerationReport report, Target target, bool enforce)
    {
        if (enforce && await context.ModerationReports.AnyAsync(x => x.TargetKind == report.TargetKind && x.TargetId == report.TargetId && x.EnforcementActive))
            throw new ConflictException("Bu hedef için zaten etkin bir yaptırım var.");
        if (report.TargetKind == "User")
        {
            var ownedBusinessIds = await context.Businesses.Where(x => x.OwnerId == target.UserId).OrderBy(x => x.Id).Select(x => x.Id).ToListAsync();
            foreach (var businessId in ownedBusinessIds) await BusinessBookingLock.AcquireByIdAsync(context, businessId);
            if (await context.UserRoleAssignments.AnyAsync(x => x.UserId == target.UserId && x.Role == UserRole.SuperAdmin))
                throw new ForbiddenException("Platform yöneticisi bu şikâyet akışıyla askıya alınamaz.");
            var user = await context.Users.IgnoreQueryFilters().SingleAsync(x => x.Id == target.UserId);
            await context.Entry(user).ReloadAsync();
            if (user.IsTrustSuspended == enforce) throw new ConflictException("Hesabın yaptırım durumu değişti.");
            user.IsTrustSuspended = enforce; user.SecurityRevision++;
            await context.AuthSessions.Where(x => x.UserId == user.Id && x.RevokedAtUtc == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAtUtc, Now).SetProperty(x => x.RevocationReason, "moderation"));
        }
        else if (report.TargetKind == "Review")
        {
            var review = await context.Reviews.IgnoreQueryFilters().SingleAsync(x => x.Id == report.TargetId);
            review.IsModerationHidden = enforce;
            await context.SaveChangesAsync();
            var summary = await context.Reviews.IgnoreQueryFilters().Where(x => x.TenantId == review.TenantId && x.IsActive && !x.IsModerationHidden)
                .GroupBy(_ => 1).Select(g => new { Average = g.Average(x => (double)x.Rating), Count = g.Count() }).SingleOrDefaultAsync();
            await context.Businesses.Where(x => x.TenantId == review.TenantId).ExecuteUpdateAsync(s => s
                .SetProperty(x => x.AverageRating, summary == null ? 0 : summary.Average)
                .SetProperty(x => x.ReviewCount, summary == null ? 0 : summary.Count));
        }
        else
        {
            var message = await context.ChatMessages.IgnoreQueryFilters().SingleAsync(x => x.Id == report.TargetId);
            message.IsModerationHidden = enforce;
        }
        report.EnforcementActive = enforce;
    }

    public async Task<IReadOnlyList<UserBlockDto>> GetBlocksAsync(Guid actor) =>
        await context.UserBlocks.AsNoTracking().Where(x => x.BlockerId == actor && x.IsActive)
            .Select(x => new UserBlockDto(x.BlockedId, x.Reason, x.CreatedAt)).Take(100).ToListAsync();

    public async Task BlockAsync(Guid actor, Guid target, string reason, bool block)
    {
        reason = TrustOperationGuard.Reason(reason);
        if (actor == target || target == Guid.Empty) throw new RequestValidationException("Geçersiz engelleme hedefi.");
        await using var tx = await context.Database.BeginTransactionAsync();
        await TrustOperationGuard.LockUsersAsync(context, actor, target);
        await EnsureOperationalActorAsync(actor);
        var record = await context.UserBlocks.SingleOrDefaultAsync(x => x.BlockerId == actor && x.BlockedId == target);
        if (record is null)
        {
            if (!block) throw new ResourceNotFoundException("Engel bulunamadı.");
            record = new UserBlock { BlockerId = actor, BlockedId = target, CreatedAt = Now };
            context.UserBlocks.Add(record);
        }
        record.IsActive = block; record.Reason = reason; record.UpdatedAt = Now;
        TrustOperationGuard.Audit(context, actor, null, target, block ? "user.blocked" : "user.unblocked", reason, Now);
        await context.SaveChangesAsync(); await tx.CommitAsync();
    }

    private async Task<Target> ResolveTargetAsync(string kind, Guid id, bool includeArchived = false)
    {
        if (id == Guid.Empty) throw new RequestValidationException("Hedef kimliği gerekli.");
        if (kind == "User")
        {
            var user = await context.Users.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id)
                ?? throw new ResourceNotFoundException("Hedef bulunamadı.");
            return new(user.Id, null, null, user.FirstName + " " + user.LastName);
        }
        if (kind == "Review")
        {
            var review = await context.Reviews.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && (includeArchived || x.IsActive))
                ?? throw new ResourceNotFoundException("Hedef bulunamadı.");
            return new(review.CustomerId, review.TenantId, review.CustomerId, review.Rating + " / 5: " + review.Comment);
        }
        if (kind == "ChatMessage")
        {
            var message = await context.ChatMessages.IgnoreQueryFilters().AsNoTracking().Where(x => x.Id == id && (includeArchived || x.IsActive))
                .Select(x => new { x.SenderId, x.TenantId, x.Body, x.Conversation.CustomerId }).SingleOrDefaultAsync()
                ?? throw new ResourceNotFoundException("Hedef bulunamadı.");
            return new(message.SenderId, message.TenantId, message.CustomerId, message.Body);
        }
        throw new RequestValidationException("Geçersiz şikâyet hedefi.");
    }

    private Task<bool> CanReadChatAsync(Guid actor, Guid tenant, Guid customer) =>
        context.UserRoleAssignments.AnyAsync(x => x.UserId == actor && ((x.TenantId == tenant &&
            context.TenantId == tenant && (x.Role == UserRole.BusinessOwner || x.Role == UserRole.Employee)) ||
            (actor == customer && x.Role == UserRole.Customer && x.TenantId == null)));

    private async Task EnsureAdminAsync(Guid actor)
    {
        await EnsureOperationalActorAsync(actor);
        if (!await context.UserRoleAssignments.AnyAsync(x => x.UserId == actor && x.TenantId == null && x.Role == UserRole.SuperAdmin))
            throw new ForbiddenException("Platform yöneticisi erişimi gerekli.");
    }
    private async Task EnsureOperationalActorAsync(Guid actor)
    {
        if (!await context.Users.AnyAsync(x => x.Id == actor && !x.IsTrustSuspended))
            throw new ForbiddenException("Aktif ve askıya alınmamış hesap gerekli.");
    }
    private sealed record Target(Guid UserId, Guid? TenantId, Guid? CustomerId, string Evidence);
}

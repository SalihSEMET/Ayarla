using Ayarla.Application.Interfaces.Services;
using Ayarla.Application.Models.Auditing;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Infrastructure.Persistence.Contexts;

namespace Ayarla.Infrastructure.Services;

public sealed class SecurityAuditWriter : ISecurityAuditWriter
{
    private readonly AppDbContext _context;

    public SecurityAuditWriter(AppDbContext context)
    {
        _context = context;
    }

    public async Task<Guid> WriteAsync(
        SecurityAuditWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var auditEvent = SecurityAuditEvent.Create(
            request.TenantId,
            request.EventType,
            request.ActorUserId,
            request.TargetEntityType,
            request.TargetEntityId,
            request.ReasonCode,
            request.Summary,
            request.OccurredAtUtc);
        _context.SecurityAuditEvents.Add(auditEvent);
        await _context.SaveChangesAsync(cancellationToken);
        return auditEvent.Id;
    }
}

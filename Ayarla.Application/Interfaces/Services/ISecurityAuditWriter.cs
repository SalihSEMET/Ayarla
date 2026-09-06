using Ayarla.Application.Models.Auditing;

namespace Ayarla.Application.Interfaces.Services;

public interface ISecurityAuditWriter
{
    /// <summary>
    /// Appends and flushes an audit event through the current request-scoped unit of work.
    /// An existing caller-owned transaction remains caller-owned and must be committed by the caller.
    /// </summary>
    Task<Guid> WriteAsync(
        SecurityAuditWriteRequest request,
        CancellationToken cancellationToken = default);
}

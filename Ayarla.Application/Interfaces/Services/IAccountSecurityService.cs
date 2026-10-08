using Ayarla.Domain.Entities.Shared;

namespace Ayarla.Application.Interfaces.Services;

public interface IAccountSecurityService
{
    void QueueInitialEmailVerification(AppUser user);
    Task<bool> VerifyLoginAsync(AppUser user, string password, string? mfaCode, CancellationToken ct);
    Task EnsureSessionAsync(AuthSession session, AppUser user, CancellationToken ct);
    Task<T> ExecuteSessionRefreshAsync<T>(AuthSession session, Func<CancellationToken, Task<T>> refresh, CancellationToken ct);
    Task RevokeFamilyAsync(Guid userId, Guid familyId, CancellationToken ct);
    Task<AuthSession> GetActiveFamilyAsync(Guid userId, Guid familyId, CancellationToken ct);
}

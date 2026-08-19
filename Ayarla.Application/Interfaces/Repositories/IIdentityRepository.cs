using Ayarla.Domain.Entities.Shared;

namespace Ayarla.Application.Interfaces.Repositories;

public interface IIdentityRepository
{
    Task<AppUser?> FindUserByNormalizedEmailAsync(string normalizedEmail, CancellationToken cancellationToken = default);
    Task<AppUser?> GetUserByIdAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<UserRoleAssignment>> GetRoleAssignmentsAsync(
        Guid userId,
        CancellationToken cancellationToken = default);
    Task<AuthSession?> FindSessionByTokenHashAsync(
        string refreshTokenHash,
        CancellationToken cancellationToken = default);
    Task AddUserAsync(AppUser user, CancellationToken cancellationToken = default);
    Task AddRoleAssignmentAsync(UserRoleAssignment roleAssignment, CancellationToken cancellationToken = default);
    Task AddSessionAsync(AuthSession session, CancellationToken cancellationToken = default);
    Task RevokeSessionFamilyAsync(
        Guid familyId,
        DateTime revokedAtUtc,
        string reason,
        CancellationToken cancellationToken = default);
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

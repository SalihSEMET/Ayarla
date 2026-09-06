using Ayarla.Application.Interfaces.Repositories;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Persistence.Repositories;

public sealed class IdentityRepository : IIdentityRepository
{
    private readonly AppDbContext _context;

    public IdentityRepository(AppDbContext context)
    {
        _context = context;
    }

    public Task<AppUser?> FindUserByNormalizedEmailAsync(
        string normalizedEmail,
        CancellationToken cancellationToken = default) =>
        _context.Users.SingleOrDefaultAsync(
            user => user.NormalizedEmail == normalizedEmail,
            cancellationToken);

    public Task<AppUser?> GetUserByIdAsync(Guid userId, CancellationToken cancellationToken = default) =>
        _context.Users.SingleOrDefaultAsync(user => user.Id == userId, cancellationToken);

    public async Task<IReadOnlyList<UserRoleAssignment>> GetRoleAssignmentsAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        await _context.UserRoleAssignments
            .Include(assignment => assignment.Tenant)
            .Where(assignment => assignment.UserId == userId)
            .ToListAsync(cancellationToken);

    public Task<AuthSession?> FindSessionByTokenHashAsync(
        string refreshTokenHash,
        CancellationToken cancellationToken = default) =>
        _context.AuthSessions.SingleOrDefaultAsync(
            session => session.RefreshTokenHash == refreshTokenHash,
            cancellationToken);

    public Task AddUserAsync(AppUser user, CancellationToken cancellationToken = default) =>
        _context.Users.AddAsync(user, cancellationToken).AsTask();

    public Task AddRoleAssignmentAsync(
        UserRoleAssignment roleAssignment,
        CancellationToken cancellationToken = default) =>
        _context.UserRoleAssignments.AddAsync(roleAssignment, cancellationToken).AsTask();

    public Task AddSessionAsync(AuthSession session, CancellationToken cancellationToken = default) =>
        _context.AuthSessions.AddAsync(session, cancellationToken).AsTask();

    public async Task RevokeSessionFamilyAsync(
        Guid familyId,
        DateTime revokedAtUtc,
        string reason,
        CancellationToken cancellationToken = default)
    {
        await _context.AuthSessions
            .Where(session =>
                session.FamilyId == familyId &&
                session.RevokedAtUtc == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(session => session.RevokedAtUtc, revokedAtUtc)
                    .SetProperty(session => session.RevocationReason, reason)
                    .SetProperty(session => session.UpdatedAt, revokedAtUtc),
                cancellationToken);
    }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        _context.SaveChangesAsync(cancellationToken);
}

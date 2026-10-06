using Ayarla.Application.Models.Auth;
using Ayarla.Domain.Enums;

namespace Ayarla.Application.Interfaces;

public interface IJwtProvider
{
    AccessTokenResult GenerateAccessToken(
        Guid userId,
        string email,
        IReadOnlyCollection<UserRole> roles,
        Guid? tenantId);

    AccessTokenResult GenerateAccessToken(Guid userId, string email,
        IReadOnlyCollection<UserRole> roles, Guid? tenantId, Guid familyId,
        long securityRevision, bool mfaVerified) => GenerateAccessToken(userId, email, roles, tenantId);
}

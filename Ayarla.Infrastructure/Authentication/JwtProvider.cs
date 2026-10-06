using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Models.Auth;
using Ayarla.Domain.Enums;
using Microsoft.IdentityModel.Tokens;

namespace Ayarla.Infrastructure.Authentication;

public class JwtProvider : IJwtProvider
{
    private readonly JwtOptions _options;
    private readonly TimeProvider _timeProvider;

    public JwtProvider(JwtOptions options, TimeProvider timeProvider)
    {
        _options = options;
        _timeProvider = timeProvider;
    }

    public AccessTokenResult GenerateAccessToken(
        Guid userId,
        string email,
        IReadOnlyCollection<UserRole> roles,
        Guid? tenantId) => GenerateAccessToken(userId, email, roles, tenantId, Guid.Empty, 0, false);

    public AccessTokenResult GenerateAccessToken(Guid userId, string email,
        IReadOnlyCollection<UserRole> roles, Guid? tenantId, Guid familyId,
        long securityRevision, bool mfaVerified)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new(JwtRegisteredClaimNames.Email, email),
            new(JwtRegisteredClaimNames.Jti, Guid.CreateVersion7().ToString())
        };

        claims.Add(new Claim("session_family", familyId.ToString()));
        claims.Add(new Claim("security_revision", securityRevision.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        if (mfaVerified) claims.Add(new Claim("amr", "mfa"));

        claims.AddRange(roles
            .Distinct()
            .Select(role => new Claim(ClaimTypes.Role, role.ToString())));

        if (tenantId.HasValue)
        {
            claims.Add(new Claim("tenant_id", tenantId.Value.ToString()));
        }

        var securityKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SecretKey));
        var credentials = new SigningCredentials(securityKey, SecurityAlgorithms.HmacSha256);
        var issuedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var expiresAtUtc = issuedAtUtc.AddMinutes(_options.AccessTokenExpiryMinutes);

        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            notBefore: issuedAtUtc,
            expires: expiresAtUtc,
            signingCredentials: credentials);

        return new AccessTokenResult(
            new JwtSecurityTokenHandler().WriteToken(token),
            expiresAtUtc);
    }
}

using System.Security.Cryptography;
using System.Text;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Models.Auth;
using Microsoft.IdentityModel.Tokens;

namespace Ayarla.Infrastructure.Authentication;

public sealed class RefreshTokenProvider : IRefreshTokenProvider
{
    public RefreshTokenValue GenerateToken()
    {
        var token = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(64));
        return new RefreshTokenValue(token, HashToken(token));
    }

    public string HashToken(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new ArgumentException("Refresh token is required.", nameof(token));
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }
}

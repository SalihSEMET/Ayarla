using System.Security.Cryptography;
using System.Text;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Models.Auth;
using Microsoft.IdentityModel.Tokens;

namespace Ayarla.Infrastructure.Authentication;

public sealed class RefreshTokenProvider : IRefreshTokenProvider
{
    private const string ReplacementTokenDomain = "Ayarla.RefreshToken.Replacement.v1";

    public RefreshTokenValue GenerateToken()
    {
        var token = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(64));
        return new RefreshTokenValue(token, HashToken(token));
    }

    public RefreshTokenValue GenerateReplacementToken(
        string currentRefreshToken,
        Guid refreshAttemptId)
    {
        if (string.IsNullOrWhiteSpace(currentRefreshToken))
        {
            throw new ArgumentException(
                "Current refresh token is required.",
                nameof(currentRefreshToken));
        }

        if (refreshAttemptId == Guid.Empty)
        {
            throw new ArgumentException(
                "Refresh attempt ID is required.",
                nameof(refreshAttemptId));
        }

        var key = Encoding.UTF8.GetBytes(currentRefreshToken);
        var input = Encoding.UTF8.GetBytes(
            $"{ReplacementTokenDomain}:{refreshAttemptId:D}");
        var token = Base64UrlEncoder.Encode(HMACSHA512.HashData(key, input));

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

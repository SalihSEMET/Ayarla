using Ayarla.Application.Models.Auth;

namespace Ayarla.Application.Interfaces;

public interface IRefreshTokenProvider
{
    RefreshTokenValue GenerateToken();
    RefreshTokenValue GenerateReplacementToken(string currentRefreshToken, Guid refreshAttemptId);
    string HashToken(string token);
}

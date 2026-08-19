using Ayarla.Application.Models.Auth;

namespace Ayarla.Application.Interfaces;

public interface IRefreshTokenProvider
{
    RefreshTokenValue GenerateToken();
    string HashToken(string token);
}

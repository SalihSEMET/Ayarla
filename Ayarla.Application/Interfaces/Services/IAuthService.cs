using Ayarla.Application.DTOs.Auth;

namespace Ayarla.Application.Interfaces.Services;

public interface IAuthService
{
    Task<AuthResponseDto> RegisterAsync(RegisterDto request, CancellationToken cancellationToken = default);
    Task<AuthResponseDto> LoginAsync(LoginDto request, CancellationToken cancellationToken = default);
    Task<AuthResponseDto> RefreshAsync(
        string refreshToken,
        Guid refreshAttemptId,
        CancellationToken cancellationToken = default);
    Task RevokeAsync(
        string refreshToken,
        string? deviceInstallationId = null,
        CancellationToken cancellationToken = default);
    Task<AuthResponseDto> SelectTenantAsync(
        Guid userId,
        Guid tenantId,
        CancellationToken cancellationToken = default);
    Task<AuthResponseDto> CreateSessionAsync(
        Guid userId,
        Guid? tenantId,
        CancellationToken cancellationToken = default);
}

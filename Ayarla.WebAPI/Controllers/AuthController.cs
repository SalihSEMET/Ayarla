using Ayarla.Application.DTOs.Auth;
using Ayarla.Application.Interfaces.Services;
using Ayarla.WebAPI.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Ayarla.WebAPI.Authorization;
using System.Security.Claims;

namespace Ayarla.WebAPI.Controllers;

[ApiController]
[Route("api/[controller]")]
[EnableRateLimiting(RateLimitPolicies.Identity)]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;
    public AuthController(IAuthService authService)
    {
        _authService = authService;
    }

    [AllowAnonymous]
    [HttpPost("register")]
    public async Task<IActionResult> Register(
        [FromBody] RegisterDto request,
        CancellationToken cancellationToken)
    {
        var result = await _authService.RegisterAsync(request, cancellationToken);
        return Ok(result);
    }
    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<IActionResult> Login(
        [FromBody] LoginDto request,
        CancellationToken cancellationToken)
    {
        var result = await _authService.LoginAsync(request, cancellationToken);
        return Ok(result);
    }

    [AllowAnonymous]
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh(
        [FromBody] RefreshSessionDto request,
        CancellationToken cancellationToken)
    {
        return Ok(await _authService.RefreshAsync(
            request.RefreshToken,
            request.RefreshAttemptId ?? Guid.CreateVersion7(),
            cancellationToken));
    }

    [AllowAnonymous]
    [HttpPost("revoke")]
    public async Task<IActionResult> Revoke(
        [FromBody] RefreshTokenDto request,
        CancellationToken cancellationToken)
    {
        await _authService.RevokeAsync(
            request.RefreshToken,
            request.DeviceInstallationId,
            cancellationToken);
        return NoContent();
    }

    [Authorize]
    [HttpPost("select-tenant")]
    public async Task<IActionResult> SelectTenant(
        [FromBody] SelectTenantDto request,
        CancellationToken cancellationToken)
    {
        return Ok(await _authService.SelectTenantWithSessionAsync(
            User.GetRequiredUserId(),
            request.TenantId,
            Guid.Parse(User.FindFirstValue("session_family")!),
            cancellationToken));
    }
}

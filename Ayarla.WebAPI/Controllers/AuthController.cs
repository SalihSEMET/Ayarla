using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Ayarla.Application.DTOs.Auth;
using Ayarla.Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Ayarla.WebAPI.Authorization;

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
        try
        {
            var result = await _authService.RegisterAsync(request, cancellationToken);
            return Ok(result);
        }
        catch(Exception ex)
        {
            return BadRequest(new {message = ex.Message});
        }
    }
    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<IActionResult> Login(
        [FromBody] LoginDto request,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await _authService.LoginAsync(request, cancellationToken);
            return Ok(result);
        }
        catch(Exception ex)
        {
            return BadRequest(new {message = ex.Message});
        }
    }

    [AllowAnonymous]
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh(
        [FromBody] RefreshTokenDto request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _authService.RefreshAsync(request.RefreshToken, cancellationToken));
        }
        catch (Exception ex)
        {
            return Unauthorized(new { message = ex.Message });
        }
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
        var subject = User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        if (!Guid.TryParse(subject, out var userId))
        {
            return Unauthorized(new { message = "User ID claim is missing." });
        }

        try
        {
            return Ok(await _authService.SelectTenantAsync(
                userId,
                request.TenantId,
                cancellationToken));
        }
        catch (Exception ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = ex.Message });
        }
    }
}

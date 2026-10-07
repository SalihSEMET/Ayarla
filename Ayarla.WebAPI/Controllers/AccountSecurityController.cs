using System.Security.Claims;
using Ayarla.Application.DTOs.Auth;
using Ayarla.Application.Exceptions;
using Ayarla.Infrastructure.Services;
using Ayarla.WebAPI.Authentication;
using Ayarla.WebAPI.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Ayarla.WebAPI.Controllers;

[ApiController, Route("api/account-security"), Authorize, EnableRateLimiting(RateLimitPolicies.Identity)]
public sealed class AccountSecurityController(AccountSecurityService service) : ControllerBase
{
    private Guid UserId => User.GetRequiredUserId();
    private Guid FamilyId => Guid.Parse(User.FindFirstValue("session_family")!);

    [HttpGet]
    public async Task<IActionResult> Account(CancellationToken ct) => Ok(await service.GetAccountAsync(UserId, ct));

    [AllowAnonymous, HttpPost("forgot-password")]
    public async Task<IActionResult> Forgot(ForgotPasswordDto request, CancellationToken ct)
    {
        return Ok(await service.RequestPasswordResetCodeAsync(request.Email, ct));
    }

    [AllowAnonymous, HttpPost("verify-password-reset-code")]
    public async Task<IActionResult> VerifyResetCode(VerifyPasswordResetCodeDto request, CancellationToken ct) =>
        Ok(await service.VerifyPasswordResetCodeAsync(request, ct));

    [AllowAnonymous, HttpPost("reset-password")]
    public async Task<IActionResult> Reset(ResetPasswordDto request, CancellationToken ct)
    {
        await service.ConsumeTokenAsync(request.Token, "reset-password", request.NewPassword, ct);
        return NoContent();
    }

    [AllowAnonymous, HttpPost("verify-email")]
    public async Task<IActionResult> Verify(ConsumeAccountTokenDto request, CancellationToken ct)
    {
        await service.ConsumeTokenAsync(request.Token, "verify-email", null, ct);
        return NoContent();
    }

    [HttpPost("request-email-verification")]
    public async Task<IActionResult> RequestVerification(CancellationToken ct)
    {
        var account = await service.GetAccountAsync(UserId, ct);
        await service.RequestTokenAsync(account.Email, "verify-email", ct);
        return NoContent();
    }

    [HttpPost("change-password")]
    public async Task<IActionResult> Change(ChangePasswordDto request, CancellationToken ct)
    {
        try { await service.ChangePasswordAsync(UserId, request, ct); }
        catch (AuthenticationFailedException exception) { throw new RequestValidationException(exception.Message); }
        return NoContent();
    }

    [HttpGet("sessions")]
    public async Task<IActionResult> Sessions(CancellationToken ct) => Ok(await service.GetSessionsAsync(UserId, FamilyId, ct));
    [HttpDelete("sessions/{familyId:guid}")]
    public async Task<IActionResult> Revoke(Guid familyId, CancellationToken ct)
    {
        await service.RevokeFamilyAsync(UserId, familyId, ct);
        return NoContent();
    }
    [HttpDelete("sessions")]
    public async Task<IActionResult> RevokeAll(CancellationToken ct)
    {
        await service.RevokeAllAsync(UserId, ct);
        return NoContent();
    }
    [HttpPost("mfa/enroll")]
    public async Task<IActionResult> Enroll(MfaProofDto request, CancellationToken ct)
    {
        try { return Ok(await service.BeginMfaAsync(UserId, request, ct)); }
        catch (AuthenticationFailedException exception) { throw new RequestValidationException(exception.Message); }
    }
    [HttpPost("mfa/confirm")]
    public async Task<IActionResult> Confirm(MfaProofDto request, CancellationToken ct) =>
        Ok(await service.ConfirmMfaAsync(UserId, request.Code ?? string.Empty, ct));
}

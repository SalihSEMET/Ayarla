using System.ComponentModel.DataAnnotations;

namespace Ayarla.Application.DTOs.Auth;

public sealed class ForgotPasswordDto
{
    [Required, EmailAddress, StringLength(320)]
    public string Email { get; init; } = string.Empty;
}

public sealed class ConsumeAccountTokenDto
{
    [Required, StringLength(100, MinimumLength = 40)]
    public string Token { get; init; } = string.Empty;
}

public sealed class ResetPasswordDto
{
    [Required, StringLength(100, MinimumLength = 40)]
    public string Token { get; init; } = string.Empty;
    [Required, StringLength(200, MinimumLength = 10)]
    public string NewPassword { get; init; } = string.Empty;
}

public sealed class VerifyPasswordResetCodeDto
{
    [Required, StringLength(2000, MinimumLength = 40)]
    public string ChallengeId { get; init; } = string.Empty;
    [Required, RegularExpression(@"\A[0-9]{6}\z")]
    public string Code { get; init; } = string.Empty;
}

public sealed record PasswordResetCodeRequestDto(string Message, string ChallengeId, int ResendAfterSeconds);
public sealed record PasswordResetGrantDto(string Token, int ExpiresInSeconds);

public sealed class ChangePasswordDto
{
    [Required, StringLength(200)]
    public string CurrentPassword { get; init; } = string.Empty;
    [Required, StringLength(200, MinimumLength = 10)]
    public string NewPassword { get; init; } = string.Empty;
    [StringLength(100)]
    public string? MfaCode { get; init; }
}

public sealed class MfaProofDto
{
    [Required, StringLength(200)]
    public string Password { get; init; } = string.Empty;
    [StringLength(100)]
    public string? Code { get; init; }
}

public sealed record AccountSecurityDto(string Email, bool EmailVerified, bool MfaEnabled, bool MfaRequired);
public sealed record AccountSessionDto(Guid FamilyId, Guid? TenantId, DateTime CreatedAtUtc,
    DateTime ExpiresAtUtc, bool IsCurrent, bool MfaVerified);
public sealed record MfaEnrollmentDto(string Secret, string AuthenticatorUri);

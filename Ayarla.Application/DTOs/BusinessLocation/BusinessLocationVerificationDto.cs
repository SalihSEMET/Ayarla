namespace Ayarla.Application.DTOs.BusinessLocation;

public sealed class BusinessLocationVerificationDto
{
    public string VerificationToken { get; init; } = string.Empty;
    public DateTime ExpiresAtUtc { get; init; }
    public string DisplayAddress { get; init; } = string.Empty;
    public string Attribution { get; init; } = string.Empty;
}

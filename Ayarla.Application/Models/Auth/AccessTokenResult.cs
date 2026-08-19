namespace Ayarla.Application.Models.Auth;

public sealed record AccessTokenResult(string Token, DateTime ExpiresAtUtc);

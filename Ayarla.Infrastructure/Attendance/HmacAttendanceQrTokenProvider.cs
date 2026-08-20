using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Models.Attendance;

namespace Ayarla.Infrastructure.Attendance;

public sealed class HmacAttendanceQrTokenProvider : IAttendanceQrTokenProvider
{
    private const byte TokenVersion = 1;
    private const int PayloadLength = 41;
    private const int SignatureLength = 32;

    private readonly byte[] _signingKey;
    private readonly AttendanceQrOptions _options;
    private readonly TimeProvider _timeProvider;

    public HmacAttendanceQrTokenProvider(
        AttendanceQrOptions options,
        TimeProvider timeProvider)
    {
        _options = options;
        _timeProvider = timeProvider;
        _signingKey = Encoding.UTF8.GetBytes(options.SigningKey);

        if (_signingKey.Length < 32)
        {
            throw new InvalidOperationException(
                "AttendanceQr:SigningKey is required and must contain at least 32 bytes.");
        }

        if (options.RefreshIntervalSeconds is < 10 or > 120)
        {
            throw new InvalidOperationException(
                "Attendance QR refresh interval must be between 10 and 120 seconds.");
        }

        if (options.TokenLifetimeSeconds < options.RefreshIntervalSeconds ||
            options.TokenLifetimeSeconds > 180)
        {
            throw new InvalidOperationException(
                "Attendance QR lifetime must cover one refresh interval and cannot exceed 180 seconds.");
        }

        if (options.AllowedClockSkewSeconds is < 0 or > 30)
        {
            throw new InvalidOperationException(
                "Attendance QR clock skew must be between 0 and 30 seconds.");
        }
    }

    public int RefreshIntervalSeconds => _options.RefreshIntervalSeconds;

    public AttendanceQrTokenResult Issue(Guid businessId)
    {
        if (businessId == Guid.Empty)
        {
            throw new ArgumentException("Business ID is required.", nameof(businessId));
        }

        var nowUnix = _timeProvider.GetUtcNow().ToUnixTimeSeconds();
        var issuedAtUnix = nowUnix - nowUnix % _options.RefreshIntervalSeconds;
        var tokenId = Guid.NewGuid();
        Span<byte> payload = stackalloc byte[PayloadLength];
        payload[0] = TokenVersion;
        businessId.TryWriteBytes(payload[1..17]);
        BinaryPrimitives.WriteInt64BigEndian(payload[17..25], issuedAtUnix);
        tokenId.TryWriteBytes(payload[25..41]);

        Span<byte> signature = stackalloc byte[SignatureLength];
        HMACSHA256.HashData(_signingKey, payload, signature);
        Span<byte> tokenBytes = stackalloc byte[PayloadLength + SignatureLength];
        payload.CopyTo(tokenBytes);
        signature.CopyTo(tokenBytes[PayloadLength..]);

        var issuedAtUtc = DateTimeOffset.FromUnixTimeSeconds(issuedAtUnix);
        return new AttendanceQrTokenResult(
            Base64UrlEncode(tokenBytes),
            businessId,
            tokenId,
            issuedAtUtc,
            issuedAtUtc.AddSeconds(_options.TokenLifetimeSeconds));
    }

    public AttendanceQrTokenResult Validate(string token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 512)
        {
            throw InvalidToken();
        }

        byte[] tokenBytes;
        try
        {
            tokenBytes = Base64UrlDecode(token);
        }
        catch (FormatException)
        {
            throw InvalidToken();
        }

        if (tokenBytes.Length != PayloadLength + SignatureLength)
        {
            throw InvalidToken();
        }

        var payload = tokenBytes.AsSpan(0, PayloadLength);
        var suppliedSignature = tokenBytes.AsSpan(PayloadLength, SignatureLength);
        Span<byte> expectedSignature = stackalloc byte[SignatureLength];
        HMACSHA256.HashData(_signingKey, payload, expectedSignature);
        if (!CryptographicOperations.FixedTimeEquals(suppliedSignature, expectedSignature) ||
            payload[0] != TokenVersion)
        {
            throw InvalidToken();
        }

        var businessId = new Guid(payload[1..17]);
        var issuedAtUnix = BinaryPrimitives.ReadInt64BigEndian(payload[17..25]);
        var tokenId = new Guid(payload[25..41]);
        if (businessId == Guid.Empty || tokenId == Guid.Empty ||
            issuedAtUnix % _options.RefreshIntervalSeconds != 0)
        {
            throw InvalidToken();
        }

        DateTimeOffset issuedAtUtc;
        try
        {
            issuedAtUtc = DateTimeOffset.FromUnixTimeSeconds(issuedAtUnix);
        }
        catch (ArgumentOutOfRangeException)
        {
            throw InvalidToken();
        }

        var expiresAtUtc = issuedAtUtc.AddSeconds(_options.TokenLifetimeSeconds);
        var nowUtc = _timeProvider.GetUtcNow();
        if (issuedAtUtc > nowUtc.AddSeconds(_options.AllowedClockSkewSeconds) ||
            expiresAtUtc < nowUtc)
        {
            throw InvalidToken();
        }

        return new AttendanceQrTokenResult(
            token,
            businessId,
            tokenId,
            issuedAtUtc,
            expiresAtUtc);
    }

    private static InvalidOperationException InvalidToken() =>
        new("Attendance QR token is invalid or expired.");

    private static string Base64UrlEncode(ReadOnlySpan<byte> value) =>
        Convert.ToBase64String(value)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private static byte[] Base64UrlDecode(string value)
    {
        var base64 = value.Replace('-', '+').Replace('_', '/');
        base64 = (base64.Length % 4) switch
        {
            0 => base64,
            2 => base64 + "==",
            3 => base64 + "=",
            _ => throw new FormatException("Invalid base64url length.")
        };
        return Convert.FromBase64String(base64);
    }
}

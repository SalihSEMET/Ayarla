using Ayarla.Domain.Common;
using Ayarla.Domain.Enums;

namespace Ayarla.Domain.Entities.Shared;

public class DevicePushToken : BaseEntity
{
    private DevicePushToken()
    {
    }

    public Guid UserId { get; private set; }
    public AppUser User { get; private set; } = null!;
    public string ExpoPushToken { get; private set; } = string.Empty;
    public string DeviceInstallationId { get; private set; } = string.Empty;
    public PushDevicePlatform Platform { get; private set; }
    public DateTime LastSeenAtUtc { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public static DevicePushToken Register(
        Guid userId,
        string expoPushToken,
        string deviceInstallationId,
        PushDevicePlatform platform,
        DateTime seenAtUtc)
    {
        Validate(userId, expoPushToken, deviceInstallationId, platform);
        return new DevicePushToken
        {
            UserId = userId,
            ExpoPushToken = expoPushToken.Trim(),
            DeviceInstallationId = deviceInstallationId.Trim(),
            Platform = platform,
            LastSeenAtUtc = EnsureUtc(seenAtUtc)
        };
    }

    public void Refresh(
        Guid userId,
        string deviceInstallationId,
        PushDevicePlatform platform,
        DateTime seenAtUtc)
    {
        Validate(userId, ExpoPushToken, deviceInstallationId, platform);
        UserId = userId;
        DeviceInstallationId = deviceInstallationId.Trim();
        Platform = platform;
        LastSeenAtUtc = EnsureUtc(seenAtUtc);
        IsActive = true;
        UpdatedAt = LastSeenAtUtc;
    }

    public void Deactivate(DateTime changedAtUtc)
    {
        IsActive = false;
        UpdatedAt = EnsureUtc(changedAtUtc);
    }

    private static void Validate(
        Guid userId,
        string expoPushToken,
        string deviceInstallationId,
        PushDevicePlatform platform)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("User ID is required.", nameof(userId));
        }

        var token = expoPushToken?.Trim() ?? string.Empty;
        if ((!token.StartsWith("ExponentPushToken[", StringComparison.Ordinal) &&
             !token.StartsWith("ExpoPushToken[", StringComparison.Ordinal)) ||
            !token.EndsWith(']') || token.Length > 200)
        {
            throw new ArgumentException("A valid Expo push token is required.", nameof(expoPushToken));
        }

        if (string.IsNullOrWhiteSpace(deviceInstallationId) ||
            deviceInstallationId.Trim().Length > 100)
        {
            throw new ArgumentException(
                "A valid device installation ID is required.",
                nameof(deviceInstallationId));
        }

        if (!Enum.IsDefined(platform))
        {
            throw new ArgumentOutOfRangeException(nameof(platform));
        }
    }

    private static DateTime EnsureUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}

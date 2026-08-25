using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Enums;

namespace Ayarla.Domain.Tests.Operations;

public sealed class PushDeviceTokenTests
{
    [Fact]
    public void Expo_token_registration_can_be_refreshed_and_deactivated()
    {
        var userId = Guid.CreateVersion7();
        var registration = DevicePushToken.Register(
            userId,
            "ExpoPushToken[test-token]",
            "installation-1",
            PushDevicePlatform.Android,
            new DateTime(2030, 1, 1, 8, 0, 0, DateTimeKind.Utc));

        registration.Refresh(
            userId,
            "installation-1",
            PushDevicePlatform.Android,
            new DateTime(2030, 1, 1, 9, 0, 0, DateTimeKind.Utc));
        registration.Deactivate(
            new DateTime(2030, 1, 1, 10, 0, 0, DateTimeKind.Utc));

        Assert.False(registration.IsActive);
        Assert.Equal(new DateTime(2030, 1, 1, 9, 0, 0, DateTimeKind.Utc), registration.LastSeenAtUtc);
        Assert.Throws<ArgumentException>(() => DevicePushToken.Register(
            userId,
            "invalid-token",
            "installation-1",
            PushDevicePlatform.Android,
            DateTime.UtcNow));
    }
}

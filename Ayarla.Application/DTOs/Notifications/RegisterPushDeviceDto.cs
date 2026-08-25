using Ayarla.Domain.Enums;

namespace Ayarla.Application.DTOs.Notifications;

public sealed class RegisterPushDeviceDto
{
    public string ExpoPushToken { get; set; } = string.Empty;
    public string DeviceInstallationId { get; set; } = string.Empty;
    public PushDevicePlatform Platform { get; set; }
}

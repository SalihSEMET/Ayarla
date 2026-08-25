using Ayarla.Application.DTOs.Notifications;

namespace Ayarla.Application.Interfaces.Notifications;

public interface IPushDeviceService
{
    Task RegisterAsync(
        Guid userId,
        RegisterPushDeviceDto request,
        CancellationToken cancellationToken = default);
    Task UnregisterAsync(
        Guid userId,
        string deviceInstallationId,
        CancellationToken cancellationToken = default);
}

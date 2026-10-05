namespace Ayarla.Application.Interfaces.Services;

public interface IQueueLifecycleService
{
    Task<int> ReconcileAsync(CancellationToken cancellationToken = default);
}

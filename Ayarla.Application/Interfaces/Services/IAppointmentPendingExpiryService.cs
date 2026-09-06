namespace Ayarla.Application.Interfaces.Services;

public interface IAppointmentPendingExpiryService
{
    Task<int> ProcessExpiredAsync(CancellationToken cancellationToken = default);
}

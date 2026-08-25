namespace Ayarla.Application.Interfaces.Services;

public interface IAppointmentNoShowService
{
    Task<int> ProcessOverdueAsync(CancellationToken cancellationToken = default);
}

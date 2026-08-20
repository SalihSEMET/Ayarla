using Ayarla.Application.DTOs.Notifications;

namespace Ayarla.Application.Interfaces.Notifications;

public interface IAppointmentReminderQueryService
{
    Task<IReadOnlyList<AppointmentReminderDto>> GetForCustomerAsync(
        Guid customerId,
        CancellationToken cancellationToken = default);
}

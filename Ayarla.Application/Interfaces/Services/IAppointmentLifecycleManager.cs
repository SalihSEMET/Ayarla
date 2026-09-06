using Ayarla.Application.DTOs.Appointment;
using Ayarla.Application.DTOs.Dashboard;

namespace Ayarla.Application.Interfaces.Services;

public interface IAppointmentLifecycleManager
{
    Task<TenantAppointmentDto> TransitionAsync(
        Guid actorUserId,
        bool isOwner,
        Guid appointmentId,
        AppointmentLifecycleTransitionDto request,
        CancellationToken cancellationToken = default);
}

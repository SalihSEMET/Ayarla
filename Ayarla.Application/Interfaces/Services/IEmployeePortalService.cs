using Ayarla.Application.DTOs.Dashboard;
using Ayarla.Application.DTOs.Employee;
using Ayarla.Application.DTOs.EmployeeService;

namespace Ayarla.Application.Interfaces.Services;

public interface IEmployeePortalService
{
    Task<EmployeeDto> GetProfileAsync(Guid userId);
    Task<IReadOnlyList<TenantAppointmentDto>> GetAppointmentsAsync(
        Guid userId,
        DateOnly? localDate);
    Task<IReadOnlyList<EmployeeServiceDto>> GetServicesAsync(Guid userId);
}

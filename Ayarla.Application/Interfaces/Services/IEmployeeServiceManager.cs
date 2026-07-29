using Ayarla.Application.DTOs.EmployeeService;

namespace Ayarla.Application.Interfaces.Services;
public interface IEmployeeServiceManager
{
    Task<Guid> AddServiceAsync(CreateEmployeeServiceDto request);
    Task<List<EmployeeServiceDto>> GetServicesByEmployeeIdAsync(Guid employeeId);
    Task UpdateServiceAsync(Guid id, CreateEmployeeServiceDto request);
    Task DeleteServiceAsync(Guid id);
}
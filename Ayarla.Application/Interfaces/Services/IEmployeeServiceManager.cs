using Ayarla.Application.DTOs.EmployeeService;

namespace Ayarla.Application.Interfaces.Services;
public interface IEmployeeServiceManager
{
    Task<Guid> AddServiceAsync(CreateEmployeeServiceDto request);
    Task<Guid> ProposeServiceAsync(Guid userId, ProposeEmployeeServiceDto request);
    Task<List<EmployeeServiceDto>> GetServicesByEmployeeIdAsync(Guid employeeId);
    Task UpdateServiceAsync(Guid id, CreateEmployeeServiceDto request);
    Task ApproveServiceAsync(Guid id, ApproveEmployeeServiceDto request);
    Task RejectServiceAsync(Guid id, RejectEmployeeServiceDto request);
    Task DeleteServiceAsync(Guid id);
}

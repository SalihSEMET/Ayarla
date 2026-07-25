using Ayarla.Application.DTOs.Employee;

namespace Ayarla.Application.Interfaces.Services;

public interface IEmployeeService
{
    Task<Guid> CreateEmployeeAsync(CreateEmployeeDto request);
    Task<List<EmployeeDto>> GetAllEmployeesAsync();
    Task<EmployeeDto> GetEmployeeByIdAsync(Guid id);
    Task UpdateEmployeeAsync(Guid id, CreateEmployeeDto request);
    Task DeleteEmployeeAsync(Guid id);
}
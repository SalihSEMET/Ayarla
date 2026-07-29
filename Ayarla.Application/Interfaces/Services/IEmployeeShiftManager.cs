using Ayarla.Application.DTOs.EmployeeShift;

namespace Ayarla.Application.Interfaces.Services;

public interface IEmployeeShiftManager
{
    Task<Guid> AddShiftAsync(CreateEmployeeShiftDto request);
    Task<List<EmployeeShiftDto>> GetShiftsByEmployeeIdAsync(Guid employeeId);
    Task UpdateShiftAsync(Guid id, CreateEmployeeShiftDto request);
    Task DeleteShiftAsync(Guid id);
}
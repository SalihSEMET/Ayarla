using Ayarla.Application.DTOs.EmployeeSchedule;

namespace Ayarla.Application.Interfaces.Services;

public interface IEmployeeScheduleManager
{
    Task<Guid> AddScheduleAsync(CreateEmployeeScheduleDto request);
    Task<List<EmployeeScheduleDto>> GetSchedulesByEmployeeIdAsync(Guid employeeId);
    Task UpdateScheduleAsync(Guid id, CreateEmployeeScheduleDto request);
    Task DeleteScheduleAsync(Guid id);
}

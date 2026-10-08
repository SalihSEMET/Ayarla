using Ayarla.Application.DTOs.Business;

namespace Ayarla.Application.Interfaces.Services;

public interface IBusinessOperationsManager
{
    Task<StaffOperationsAccessDto> GetAccessAsync(Guid actor, CancellationToken ct);
    Task<IReadOnlyList<OperationsEmployeeDto>> GetEmployeesAsync(Guid actor, CancellationToken ct);
    Task<IReadOnlyList<OperationsServiceDto>> GetServicesAsync(Guid actor, Guid employeeId, CancellationToken ct);
    Task<IReadOnlyList<DatedScheduleDto>> GetSchedulesAsync(Guid actor, Guid employeeId, DateOnly from, DateOnly to, CancellationToken ct);
    Task<OperationsFinanceDto> GetFinanceAsync(Guid actor, DateOnly from, DateOnly to, CancellationToken ct);
    Task<IReadOnlyList<ScheduleTemplateDto>> GetTemplatesAsync(Guid actor, Guid employeeId, CancellationToken ct);
    Task<Guid> SaveTemplateAsync(Guid actor, SaveScheduleTemplateDto request, CancellationToken ct);
    Task<int> ApplyTemplateAsync(Guid actor, ApplyScheduleTemplateDto request, CancellationToken ct);
    Task<int> CopyWeekAsync(Guid actor, CopyScheduleWeekDto request, CancellationToken ct);
    Task<int> ReplaceSchedulesAsync(Guid actor, BulkScheduleDto request, CancellationToken ct);
    Task<IReadOnlyList<AvailabilityExceptionDto>> GetExceptionsAsync(Guid actor, DateTimeOffset start, DateTimeOffset end, CancellationToken ct);
    Task<Guid> AddExceptionAsync(Guid actor, CreateAvailabilityExceptionDto request, CancellationToken ct);
    Task RemoveExceptionAsync(Guid actor, Guid id, CancellationToken ct);
    Task<IReadOnlyList<StaffPermissionDto>> GetPermissionsAsync(Guid actor, CancellationToken ct);
    Task SetPermissionsAsync(Guid actor, Guid employeeId, UpdateStaffPermissionDto request, CancellationToken ct);
}

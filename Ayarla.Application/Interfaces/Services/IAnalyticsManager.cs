using Ayarla.Application.DTOs.Analytics;

namespace Ayarla.Application.Interfaces.Services;

public interface IAnalyticsManager
{
    Task<DashboardStatsDto> GetGeneralStatsAsync(Guid tenantId, DateTime startDate, DateTime endDate);
    Task<List<EmployeePerformanceDto>> GetEmployeePerformancesAsync(Guid tenantId, DateTime startDate, DateTime endDate);
}
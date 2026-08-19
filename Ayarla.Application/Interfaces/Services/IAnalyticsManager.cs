using Ayarla.Application.DTOs.Analytics;

namespace Ayarla.Application.Interfaces.Services;

public interface IAnalyticsManager
{
    Task<DashboardStatsDto> GetGeneralStatsAsync(DateTime startDate, DateTime endDate);
    Task<List<EmployeePerformanceDto>> GetEmployeePerformancesAsync(DateTime startDate, DateTime endDate);
}

using System.Data;
using System.Data.Common;
using Ayarla.Application.DTOs.Analytics;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public class AnalyticsManager : IAnalyticsManager
{
    private readonly AppDbContext _dbContext;

    public AnalyticsManager(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<DashboardStatsDto> GetGeneralStatsAsync(DateTime startDate, DateTime endDate)
    {
        var schemaName = GetRequiredTenantSchema();
        var stats = new DashboardStatsDto();

        var connection = _dbContext.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open) await connection.OpenAsync();

        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = $@"
                SELECT 
                    COUNT(Id) AS TotalAppointments,
                    SUM(CASE WHEN Status = 3 THEN 1 ELSE 0 END) AS CompletedAppointments,
                    SUM(CASE WHEN Status = 4 THEN 1 ELSE 0 END) AS CanceledAppointments,
                    ISNULL(SUM(CASE WHEN Status IN (2, 3) THEN TotalPrice ELSE 0 END), 0) AS TotalRevenue
                FROM [{schemaName}].[Appointments]
                WHERE StartTime >= @startDate AND StartTime <= @endDate AND IsActive = 1";

            var pStart = cmd.CreateParameter(); pStart.ParameterName = "@startDate"; pStart.Value = startDate.Date; cmd.Parameters.Add(pStart);
            var pEnd = cmd.CreateParameter(); pEnd.ParameterName = "@endDate"; pEnd.Value = endDate.Date.AddDays(1).AddTicks(-1); cmd.Parameters.Add(pEnd);

            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                stats.TotalAppointments = reader.GetInt32(0);
                stats.CompletedAppointments = reader.GetInt32(1);
                stats.CanceledAppointments = reader.GetInt32(2);
                stats.TotalRevenue = reader.GetDecimal(3);
            }
        }
        return stats;
    }

    public async Task<List<EmployeePerformanceDto>> GetEmployeePerformancesAsync(DateTime startDate, DateTime endDate)
    {
        var schemaName = GetRequiredTenantSchema();
        var list = new List<EmployeePerformanceDto>();

        var connection = _dbContext.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open) await connection.OpenAsync();

        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = $@"
                SELECT 
                    e.FirstName + ' ' + e.LastName AS EmployeeName,
                    COUNT(a.Id) AS AppointmentCount,
                    ISNULL(SUM(CASE WHEN a.Status IN (2, 3) THEN a.TotalPrice ELSE 0 END), 0) AS RevenueGenerated
                FROM [{schemaName}].[Appointments] a
                INNER JOIN [{schemaName}].[Employees] e ON a.EmployeeId = e.Id
                WHERE a.StartTime >= @startDate AND a.StartTime <= @endDate AND a.IsActive = 1
                GROUP BY e.FirstName, e.LastName
                ORDER BY RevenueGenerated DESC";

            var pStart = cmd.CreateParameter(); pStart.ParameterName = "@startDate"; pStart.Value = startDate.Date; cmd.Parameters.Add(pStart);
            var pEnd = cmd.CreateParameter(); pEnd.ParameterName = "@endDate"; pEnd.Value = endDate.Date.AddDays(1).AddTicks(-1); cmd.Parameters.Add(pEnd);

            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                list.Add(new EmployeePerformanceDto
                {
                    EmployeeName = reader.GetString(0),
                    AppointmentCount = reader.GetInt32(1),
                    RevenueGenerated = reader.GetDecimal(2)
                });
            }
        }
        return list;
    }

    private string GetRequiredTenantSchema()
    {
        if (string.IsNullOrWhiteSpace(_dbContext.TenantSchema))
        {
            throw new UnauthorizedAccessException("A tenant context is required for this operation.");
        }

        return _dbContext.TenantSchema;
    }
}

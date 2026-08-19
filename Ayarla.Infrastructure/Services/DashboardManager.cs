using System.Data;
using System.Data.Common;
using Ayarla.Application.DTOs.Dashboard;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public class DashboardManager : IDashboardManager
{
    private readonly AppDbContext _dbContext;

    public DashboardManager(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<List<TenantAppointmentDto>> GetAppointmentsAsync()
    {
        var schemaName = GetRequiredTenantSchema();
        var appointments = new List<TenantAppointmentDto>();

        var connection = _dbContext.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open) await connection.OpenAsync();

        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = $@"
                SELECT 
                    a.Id, 
                    u.FirstName + ' ' + u.LastName AS CustomerName,
                    e.FirstName + ' ' + e.LastName AS EmployeeName,
                    s.ServiceName,
                    a.StartTime, 
                    a.EndTime, 
                    a.Status, 
                    a.TotalPrice, 
                    a.CustomerNote
                FROM [{schemaName}].[Appointments] a
                INNER JOIN [dbo].[Users] u ON a.CustomerId = u.Id
                INNER JOIN [{schemaName}].[Employees] e ON a.EmployeeId = e.Id
                INNER JOIN [{schemaName}].[EmployeeServices] s ON a.EmployeeServiceId = s.Id
                ORDER BY a.StartTime DESC";

            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                appointments.Add(new TenantAppointmentDto
                {
                    Id = reader.GetGuid(0),
                    CustomerName = reader.GetString(1),
                    EmployeeName = reader.GetString(2),
                    ServiceName = reader.GetString(3),
                    StartTime = reader.GetDateTime(4),
                    EndTime = reader.GetDateTime(5),
                    Status = reader.GetInt32(6),
                    TotalPrice = reader.GetDecimal(7),
                    CustomerNote = reader.IsDBNull(8) ? null : reader.GetString(8)
                });
            }
        }
        return appointments;
    }

    public async Task<bool> UpdateAppointmentStatusAsync(Guid appointmentId, int newStatus)
    {
        var schemaName = GetRequiredTenantSchema();
        
        var connection = _dbContext.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open) await connection.OpenAsync();

        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = $"UPDATE [{schemaName}].[Appointments] SET Status = @status, UpdatedAt = @updatedAt WHERE Id = @id";
            
            var pStatus = cmd.CreateParameter(); pStatus.ParameterName = "@status"; pStatus.Value = newStatus; cmd.Parameters.Add(pStatus);
            var pDate = cmd.CreateParameter(); pDate.ParameterName = "@updatedAt"; pDate.Value = DateTime.UtcNow; cmd.Parameters.Add(pDate);
            var pId = cmd.CreateParameter(); pId.ParameterName = "@id"; pId.Value = appointmentId; cmd.Parameters.Add(pId);

            int affectedRows = await cmd.ExecuteNonQueryAsync();
            return affectedRows > 0;
        }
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

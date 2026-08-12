using System.Data;
using System.Data.Common;
using Ayarla.Application.DTOs.Appointment;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public class AppointmentManager : IAppointmentManager
{
    private readonly AppDbContext _dbcontext;
    
    public AppointmentManager(AppDbContext dbContext)
    {
        _dbcontext = dbContext;
    }
    
    public async Task<List<string>> GetAvailableTimeSlotsAsync(Guid tenantId, Guid employeeId, Guid serviceId, DateTime date)
    {
        string schemaName = $"tenant_{tenantId.ToString().Replace("-", "").Substring(0, 10)}";
        var availableSlots = new List<string>();
        
        var connection = _dbcontext.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open) await connection.OpenAsync();
        
        int durationInMinutes = 0;
        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = $"SELECT DurationInMinutes FROM [{schemaName}].[EmployeeServices] WHERE Id = @serviceId AND IsActive = 1";
            var paramId = cmd.CreateParameter();
            paramId.ParameterName = "@serviceId";
            paramId.Value = serviceId;
            cmd.Parameters.Add(paramId);

            var result = await cmd.ExecuteScalarAsync();
            
            if (result == null) 
                throw new Exception($"Service not found! Please check the following diagram in SSMS: [{schemaName}]. Searched Service ID: {serviceId}");
                
            durationInMinutes = Convert.ToInt32(result);
        }
        
        TimeSpan shiftStart, shiftEnd;
        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = $"SELECT StartTime, EndTime FROM [{schemaName}].[EmployeeShiftLogs] WHERE EmployeeId = @empId AND CONVERT(date,ShiftDate) = @date AND IsActive = 1";
            
            var pEmp = cmd.CreateParameter(); pEmp.ParameterName = "@empId"; pEmp.Value = employeeId;
            var pDate = cmd.CreateParameter(); pDate.ParameterName = "@date"; pDate.Value = date.Date;
            cmd.Parameters.Add(pEmp); cmd.Parameters.Add(pDate);

            using var reader = await cmd.ExecuteReaderAsync();
            
            if (!await reader.ReadAsync()) 
                throw new Exception($"The employee's shift for that day could not be found! Diagram: [{schemaName}], Employee ID: {employeeId}, Date: {date:yyyy-MM-dd}");

            shiftStart = reader.GetFieldValue<TimeSpan>(0);
            shiftEnd = reader.GetFieldValue<TimeSpan>(1);
        }
        
        var existingAppointments = new List<(DateTime Start, DateTime End)>();
        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = $"SELECT StartTime, EndTime FROM [{schemaName}].[Appointments] WHERE EmployeeId = @empId AND CONVERT(date,StartTime) = @date AND Status IN (1,2) AND IsActive = 1";
            
            var pEmp2 = cmd.CreateParameter(); pEmp2.ParameterName = "@empId"; pEmp2.Value = employeeId;
            var pDate2 = cmd.CreateParameter(); pDate2.ParameterName = "@date"; pDate2.Value = date.Date;
            cmd.Parameters.Add(pEmp2); cmd.Parameters.Add(pDate2);

            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                existingAppointments.Add((reader.GetDateTime(0), reader.GetDateTime(1)));
            }
        }
        
        var currentTime = shiftStart;
        while (currentTime.Add(TimeSpan.FromMinutes(durationInMinutes)) <= shiftEnd)
        {
            var slotStart = date.Date.Add(currentTime);
            var slotEnd = date.Date.Add(currentTime.Add(TimeSpan.FromMinutes(durationInMinutes)));

            bool isOverlapping = existingAppointments.Any(a => slotStart < a.End && slotEnd > a.Start);
            if (!isOverlapping)
            {
                availableSlots.Add(currentTime.ToString(@"hh\:mm"));
            }
            currentTime = currentTime.Add(TimeSpan.FromMinutes(15));
        }
        return availableSlots;
    }
    public async Task<Guid> CreateAppointmentAsync(Guid customerId, CreateAppointmentDto request)
    {
        string schemaName = $"tenant_{request.TenantId.ToString().Replace("-", "").Substring(0, 10)}";
        var availableSlots = await GetAvailableTimeSlotsAsync(request.TenantId, request.EmployeeId, request.EmployeeServiceId, request.AppointmentDate);
        
        if (!availableSlots.Contains(request.StartTime.ToString(@"hh\:mm")))
        {
            throw new Exception("Unfortunately, the time zone you selected is already booked.");
        }

        decimal price = 0;
        int duration = 0;
        
        var connection = _dbcontext.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open) await connection.OpenAsync();
        
        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = $"SELECT Price, DurationInMinutes FROM [{schemaName}].[EmployeeServices] WHERE Id = @serviceId";
            var pId = cmd.CreateParameter(); pId.ParameterName = "@serviceId"; pId.Value = request.EmployeeServiceId;
            cmd.Parameters.Add(pId);

            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                price = reader.GetDecimal(0);
                duration = reader.GetInt32(1);
            }
        }
        
        var startDateTime = request.AppointmentDate.Date.Add(request.StartTime);
        var endDateTime = startDateTime.AddMinutes(duration);
        var appointmentId = Guid.NewGuid();
        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = $@"
                INSERT INTO [{schemaName}].[Appointments] 
                (Id, CustomerId, EmployeeId, EmployeeServiceId, StartTime, EndTime, Status, TotalPrice, CustomerNote, CreatedAt, IsActive)
                VALUES 
                (@p0, @p1, @p2, @p3, @p4, @p5, @p6, @p7, @p8, @p9, @p10)";
                
            var p0 = cmd.CreateParameter(); p0.ParameterName = "@p0"; p0.Value = appointmentId; cmd.Parameters.Add(p0);
            var p1 = cmd.CreateParameter(); p1.ParameterName = "@p1"; p1.Value = customerId; cmd.Parameters.Add(p1);
            var p2 = cmd.CreateParameter(); p2.ParameterName = "@p2"; p2.Value = request.EmployeeId; cmd.Parameters.Add(p2);
            var p3 = cmd.CreateParameter(); p3.ParameterName = "@p3"; p3.Value = request.EmployeeServiceId; cmd.Parameters.Add(p3);
            var p4 = cmd.CreateParameter(); p4.ParameterName = "@p4"; p4.Value = startDateTime; cmd.Parameters.Add(p4);
            var p5 = cmd.CreateParameter(); p5.ParameterName = "@p5"; p5.Value = endDateTime; cmd.Parameters.Add(p5);
            var p6 = cmd.CreateParameter(); p6.ParameterName = "@p6"; p6.Value = 1; cmd.Parameters.Add(p6); 
            var p7 = cmd.CreateParameter(); p7.ParameterName = "@p7"; p7.Value = price; cmd.Parameters.Add(p7);
            var p8 = cmd.CreateParameter(); p8.ParameterName = "@p8"; 
            p8.Value = string.IsNullOrEmpty(request.CustomerNote) ? DBNull.Value : request.CustomerNote; 
            cmd.Parameters.Add(p8);
            
            var p9 = cmd.CreateParameter(); p9.ParameterName = "@p9"; p9.Value = DateTime.UtcNow; cmd.Parameters.Add(p9);
            var p10 = cmd.CreateParameter(); p10.ParameterName = "@p10"; p10.Value = true; cmd.Parameters.Add(p10);

            await cmd.ExecuteNonQueryAsync();
        }
            
        return appointmentId;
    }
}
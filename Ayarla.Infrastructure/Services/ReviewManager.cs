using System.Data;
using System.Data.Common;
using Ayarla.Application.DTOs.Review;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public class ReviewManager : IReviewManager
{
    private readonly AppDbContext _dbContext;

    public ReviewManager(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<bool> CreateReviewAsync(Guid customerId, CreateReviewDto request)
    {
        if (request.Rating < 1 || request.Rating > 5) 
            throw new Exception("The rating should be between 1 and 5.");

        string schemaName = $"tenant_{request.TenantId.ToString().Replace("-", "").Substring(0, 10)}";
        var connection = _dbContext.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open) await connection.OpenAsync();

        Guid employeeId = Guid.Empty;

        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = $"SELECT EmployeeId FROM [{schemaName}].[Appointments] WHERE Id = @appId AND CustomerId = @custId AND Status = 3";
            
            var pAppId = cmd.CreateParameter(); pAppId.ParameterName = "@appId"; pAppId.Value = request.AppointmentId; cmd.Parameters.Add(pAppId);
            var pCustId = cmd.CreateParameter(); pCustId.ParameterName = "@custId"; pCustId.Value = customerId; cmd.Parameters.Add(pCustId);

            var result = await cmd.ExecuteScalarAsync();
            if (result == null) 
                throw new Exception("To process your request, your appointment must be registered and marked as 'Completed'.");
                
            employeeId = (Guid)result;
        }

        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = $"SELECT COUNT(Id) FROM [{schemaName}].[Reviews] WHERE AppointmentId = @appId";
            var pAppId = cmd.CreateParameter(); pAppId.ParameterName = "@appId"; pAppId.Value = request.AppointmentId; cmd.Parameters.Add(pAppId);

            var countResult = await cmd.ExecuteScalarAsync();
            var count = countResult is null or DBNull ? 0 : Convert.ToInt32(countResult);
            if (count > 0) throw new Exception("You have already submitted a review for this appointment.");
        }

        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = $@"
                INSERT INTO [{schemaName}].[Reviews] 
                (Id, AppointmentId, CustomerId, EmployeeId, Rating, Comment, CreatedAt, IsActive) 
                VALUES (@p0, @p1, @p2, @p3, @p4, @p5, @p6, @p7)";

            var p0 = cmd.CreateParameter(); p0.ParameterName = "@p0"; p0.Value = Guid.NewGuid(); cmd.Parameters.Add(p0);
            var p1 = cmd.CreateParameter(); p1.ParameterName = "@p1"; p1.Value = request.AppointmentId; cmd.Parameters.Add(p1);
            var p2 = cmd.CreateParameter(); p2.ParameterName = "@p2"; p2.Value = customerId; cmd.Parameters.Add(p2);
            var p3 = cmd.CreateParameter(); p3.ParameterName = "@p3"; p3.Value = employeeId; cmd.Parameters.Add(p3);
            var p4 = cmd.CreateParameter(); p4.ParameterName = "@p4"; p4.Value = request.Rating; cmd.Parameters.Add(p4);
            var p5 = cmd.CreateParameter(); p5.ParameterName = "@p5"; p5.Value = string.IsNullOrEmpty(request.Comment) ? DBNull.Value : request.Comment; cmd.Parameters.Add(p5);
            var p6 = cmd.CreateParameter(); p6.ParameterName = "@p6"; p6.Value = DateTime.UtcNow; cmd.Parameters.Add(p6);
            var p7 = cmd.CreateParameter(); p7.ParameterName = "@p7"; p7.Value = true; cmd.Parameters.Add(p7);

            await cmd.ExecuteNonQueryAsync();
        }

        decimal newAverage = 0;
        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = $"SELECT AVG(CAST(Rating AS DECIMAL(3,1))) FROM [{schemaName}].[Reviews] WHERE IsActive = 1";
            var avgResult = await cmd.ExecuteScalarAsync();
            if (avgResult != DBNull.Value) newAverage = Convert.ToDecimal(avgResult);
        }

        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = $"UPDATE [dbo].[Businesses] SET AvarageRating = @avg WHERE TenantId = @tId";
            var pAvg = cmd.CreateParameter(); pAvg.ParameterName = "@avg"; pAvg.Value = newAverage; cmd.Parameters.Add(pAvg);
            var pTid = cmd.CreateParameter(); pTid.ParameterName = "@tId"; pTid.Value = request.TenantId; cmd.Parameters.Add(pTid);
            
            await cmd.ExecuteNonQueryAsync();
        }

        return true;
    }
    public async Task<List<ReviewDto>> GetTenantReviewsAsync(Guid tenantId)
    {
        string schemaName = $"tenant_{tenantId.ToString().Replace("-", "").Substring(0, 10)}";
        var reviews = new List<ReviewDto>();
        var connection = _dbContext.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open) await connection.OpenAsync();

        using (var cmd = connection.CreateCommand())
    {
        cmd.CommandText = $@"
            SELECT r.Id, u.FirstName + ' ' + u.LastName, r.Rating, r.Comment, r.CreatedAt
            FROM [{schemaName}].[Reviews] r
            INNER JOIN [dbo].[Users] u ON r.CustomerId = u.Id
            WHERE r.IsActive = 1
            ORDER BY r.CreatedAt DESC";

        using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            reviews.Add(new ReviewDto {
                Id = reader.GetGuid(0),
                CustomerName = reader.GetString(1),
                Rating = reader.GetInt32(2),
                Comment = reader.IsDBNull(3) ? null : reader.GetString(3),
                CreatedAt = reader.GetDateTime(4)
                });
            }
        }    return reviews;
    }
}

using Ayarla.Application.DTOs.Discovery;
using Ayarla.Application.Interfaces.Repositories;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Entities;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public class DiscoveryManager : IDiscoveryManager
{
    private readonly IGenericRepository<Business> _businessRepository;
    private readonly AppDbContext _dbContext;

    public DiscoveryManager(IGenericRepository<Business> businessRepository, AppDbContext dbContext)
    {
        _businessRepository = businessRepository;
        _dbContext = dbContext;
    }
    public async Task<List<PublicBusinessDto>> GetAllBusinessesAsync(string? city = null)
    {
        var query = await _businessRepository.GetAllAsync();
        if (!string.IsNullOrEmpty(city))
        {
            query = query.Where(b => b.City.ToLower() == city.ToLower());
        }
        var businessList = query.ToList();
        var dtoList = new List<PublicBusinessDto>();

        foreach (var b in businessList)
        {
            dtoList.Add(new PublicBusinessDto
            {
                TenantId = b.TenantId,
                BusinessName = b.Name,
                Category = b.Category,
                City = b.City,
                District = b.District,
                Neighborhood = b.Neighborhood
            });
        }
        return dtoList;
    }
    public async Task<List<PublicEmployeeDto>> GetEmployeesByTenantAsync(Guid tenantId)
    {
        string schemaName = $"tenant_{tenantId.ToString().Replace("-", "").Substring(0, 10)}";
        string sql = $"SELECT Id, FirstName, LastName, Title FROM [{schemaName}].[Employees] WHERE IsActive = 1";

        var employees = await _dbContext.Database.SqlQueryRaw<PublicEmployeeDto>(sql).ToListAsync();
        return employees;
    }
    public async Task<List<PublicServiceDto>> GetServicesByTenantAsync(Guid tenantId)
    {
        string schemaName = $"tenant_{tenantId.ToString().Replace("-", "").Substring(0, 10)}";
        string sql = $"SELECT Id, ServiceName, DurationInMinutes, Price FROM [{schemaName}].[EmployeeServices] WHERE IsActive = 1";

        var services = await _dbContext.Database.SqlQueryRaw<PublicServiceDto>(sql).ToListAsync();
        return services;
    }
}
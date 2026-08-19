using Ayarla.Application.DTOs.Auth;
using Ayarla.Application.DTOs.Business;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Interfaces.Repositories;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using System.Data;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public class BusinessService : IBusinessService
{
    private readonly IGenericRepository<AppUser> _userRepository;
    private readonly IGenericRepository<Business> _businessRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IJwtProvider _jwtProvider;
    private readonly DbContextOptions<AppDbContext> _dbContextOptions;
    public BusinessService(
        IGenericRepository<AppUser> userRepository,
        IGenericRepository<Business> businessRepository,
        IUnitOfWork unitOfWork,
        IJwtProvider jwtProvider,
        DbContextOptions<AppDbContext> dbContextOptions
    )
    {
        _userRepository = userRepository;
        _businessRepository = businessRepository;
        _unitOfWork = unitOfWork;
        _jwtProvider = jwtProvider;
        _dbContextOptions = dbContextOptions;
    }

    private class ProvisioningTenantService : ITenantService
    {
        private readonly string _schema;
        private readonly Guid _tenantId;
        public ProvisioningTenantService(string schema, Guid tenantId)
        {
            _schema = schema;
            _tenantId = tenantId;
        }
        public string? GetTenantSchema() => _schema;
        public Guid? GetTenantId() => _tenantId;
    }
    public async Task<AuthResponseDto> RegisterBusinessAsync(RegisterBusinessDto request)
    {
        var newTenantId = Guid.NewGuid();
        var tenantSchemaName = $"tenant_{newTenantId.ToString().Replace("-", "").Substring(0, 10)}";

        var existingUsers = await _userRepository.FindAsync(x => x.Email == request.OwnerEmail);
        var user = existingUsers.FirstOrDefault();

        if (user != null)
        {
            bool isPasswordValid = BCrypt.Net.BCrypt.Verify(request.OwnerPassword, user.PasswordHash);
            if (!isPasswordValid)
                throw new Exception("This email address is registered in the system, but the password you entered is incorrect.");

            if (user.Role != UserRole.Customer || user.TenantId is not null)
                throw new Exception("This account cannot be converted into a business owner.");

            user.Role = UserRole.BusinessOwner;
            user.TenantId = newTenantId;
            
            _userRepository.Update(user); 
        }
        else
        {
            user = new AppUser
            {
                FirstName = request.OwnerFirstName,
                LastName = request.OwnerLastName,
                Email = request.OwnerEmail,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.OwnerPassword),
                Role = UserRole.BusinessOwner, 
                TenantId = newTenantId 
            };
            await _userRepository.AddAsync(user); 
        }

        await _unitOfWork.SaveChangesAsync(); 

        var newBusiness = new Business
        {
            TenantId = newTenantId,
            OwnerId = user.Id, 
            Name = request.BusinessName,
            Category = request.Category,
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            City = request.City,
            District = request.District,
            Neighborhood = request.Neighborhood,
            Street = request.Street,
            AddressDetail = request.AddressDetail
        };

        await _businessRepository.AddAsync(newBusiness);
        await _unitOfWork.SaveChangesAsync();

        try
        {
            var provisioningTenantService = new ProvisioningTenantService(tenantSchemaName, newTenantId);
            using var provisioningContext = new AppDbContext(_dbContextOptions, provisioningTenantService);

            var connection = provisioningContext.Database.GetDbConnection();
            if (connection.State != ConnectionState.Open)
            {
                await connection.OpenAsync();
            }

            await using (var createSchemaCommand = connection.CreateCommand())
            {
                // The identifier is derived exclusively from a server-generated Guid.
                createSchemaCommand.CommandText = $"CREATE SCHEMA [{tenantSchemaName}];";
                await createSchemaCommand.ExecuteNonQueryAsync();
            }

            var createScript = provisioningContext.Database.GenerateCreateScript();

            var commands = createScript.Split(new[] { "\r\nGO", "\nGO" }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var cmd in commands)
            {
                if (cmd.Contains($"[{tenantSchemaName}]"))
                {
                    await provisioningContext.Database.ExecuteSqlRawAsync(cmd);
                }
            }
        }
        catch (Exception ex)
        {
            throw new Exception($"The business was registered, but there was a problem with the database setup: {ex.Message}");
        }
        var token = _jwtProvider.GenerateToken(
            user.Id, 
            user.Email, 
            user.Role.ToString(), 
            tenantSchemaName, 
            newTenantId);

        return new AuthResponseDto
        {
            Token = token,
            Email = user.Email,
            Role = user.Role.ToString()
        };
    }
}

using System.Data;
using System.Text;
using Ayarla.Application.DTOs.Auth;
using Ayarla.Application.DTOs.Business;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Interfaces.Repositories;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Services;

public class BusinessService : IBusinessService
{
    private readonly IIdentityRepository _identityRepository;
    private readonly IGenericRepository<Tenant> _tenantRepository;
    private readonly IGenericRepository<Business> _businessRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IAuthService _authService;
    private readonly DbContextOptions<AppDbContext> _dbContextOptions;

    public BusinessService(
        IIdentityRepository identityRepository,
        IGenericRepository<Tenant> tenantRepository,
        IGenericRepository<Business> businessRepository,
        IUnitOfWork unitOfWork,
        IAuthService authService,
        DbContextOptions<AppDbContext> dbContextOptions)
    {
        _identityRepository = identityRepository;
        _tenantRepository = tenantRepository;
        _businessRepository = businessRepository;
        _unitOfWork = unitOfWork;
        _authService = authService;
        _dbContextOptions = dbContextOptions;
    }

    public async Task<AuthResponseDto> RegisterBusinessAsync(RegisterBusinessDto request)
    {
        var normalizedEmail = request.OwnerEmail.Trim().ToUpperInvariant();
        var user = await _identityRepository.FindUserByNormalizedEmailAsync(normalizedEmail);
        IReadOnlyList<UserRoleAssignment> existingAssignments = Array.Empty<UserRoleAssignment>();

        if (user is not null)
        {
            if (!BCrypt.Net.BCrypt.Verify(request.OwnerPassword, user.PasswordHash))
            {
                throw new UnauthorizedAccessException(
                    "This email address is registered, but the password is incorrect.");
            }

            existingAssignments = await _identityRepository.GetRoleAssignmentsAsync(user.Id);
            if (existingAssignments.All(assignment =>
                    assignment.Role != UserRole.Customer || assignment.TenantId is not null))
            {
                throw new InvalidOperationException(
                    "Only a customer account can create a business through self-service registration.");
            }

            if (existingAssignments.Any(assignment => assignment.Role == UserRole.BusinessOwner))
            {
                throw new InvalidOperationException("This user already owns a tenant.");
            }
        }

        var tenant = Tenant.Create(
            request.BusinessName,
            CreateTenantSlug(request.BusinessName));
        var tenantSchemaName = TenantSchemaName.FromTenantId(tenant.Id);

        if (user is null)
        {
            user = new AppUser
            {
                FirstName = request.OwnerFirstName.Trim(),
                LastName = request.OwnerLastName.Trim(),
                Email = request.OwnerEmail.Trim(),
                NormalizedEmail = normalizedEmail,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.OwnerPassword),
                Role = UserRole.BusinessOwner,
                TenantId = tenant.Id
            };
            var customerRole = UserRoleAssignment.Create(user.Id, UserRole.Customer);
            await _identityRepository.AddUserAsync(user);
            await _identityRepository.AddRoleAssignmentAsync(customerRole);
        }
        else
        {
            // Transitional fields are removed with the shared operational schema in Phase 2.
            user.Role = UserRole.BusinessOwner;
            user.TenantId = tenant.Id;
        }

        var ownerRole = UserRoleAssignment.Create(user.Id, UserRole.BusinessOwner, tenant.Id);
        var business = new Business
        {
            TenantId = tenant.Id,
            Tenant = tenant,
            OwnerId = user.Id,
            Name = request.BusinessName.Trim(),
            Category = request.Category.Trim(),
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            City = request.City.Trim(),
            District = request.District.Trim(),
            Neighborhood = request.Neighborhood.Trim(),
            Street = request.Street.Trim(),
            AddressDetail = request.AddressDetail.Trim()
        };

        await _tenantRepository.AddAsync(tenant);
        await _businessRepository.AddAsync(business);
        await _identityRepository.AddRoleAssignmentAsync(ownerRole);
        await _unitOfWork.SaveChangesAsync();

        await ProvisionTenantSchemaAsync(tenant.Id, tenantSchemaName);

        return await _authService.CreateSessionAsync(user.Id, tenant.Id);
    }

    private async Task ProvisionTenantSchemaAsync(Guid tenantId, string tenantSchemaName)
    {
        try
        {
            var tenantService = new ProvisioningTenantService(tenantId);
            await using var context = new AppDbContext(_dbContextOptions, tenantService);
            var connection = context.Database.GetDbConnection();
            if (connection.State != ConnectionState.Open)
            {
                await connection.OpenAsync();
            }

            await using (var createSchemaCommand = connection.CreateCommand())
            {
                createSchemaCommand.CommandText = $"CREATE SCHEMA [{tenantSchemaName}];";
                await createSchemaCommand.ExecuteNonQueryAsync();
            }

            var createScript = context.Database.GenerateCreateScript();
            var commands = createScript.Split(
                ["\r\nGO", "\nGO"],
                StringSplitOptions.RemoveEmptyEntries);

            foreach (var command in commands.Where(command => command.Contains(
                         $"[{tenantSchemaName}]",
                         StringComparison.Ordinal)))
            {
                await context.Database.ExecuteSqlRawAsync(command);
            }
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException(
                $"The business was registered, but tenant storage provisioning failed: {exception.Message}",
                exception);
        }
    }

    private static string CreateTenantSlug(string businessName)
    {
        var builder = new StringBuilder();
        var previousWasSeparator = false;

        foreach (var character in businessName.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(character))
            {
                builder.Append(character);
                previousWasSeparator = false;
            }
            else if (!previousWasSeparator && builder.Length > 0)
            {
                builder.Append('-');
                previousWasSeparator = true;
            }
        }

        var baseSlug = builder.ToString().Trim('-');
        if (string.IsNullOrWhiteSpace(baseSlug))
        {
            baseSlug = "tenant";
        }

        return $"{baseSlug}-{Guid.CreateVersion7():N}";
    }

    private sealed class ProvisioningTenantService : ITenantService
    {
        private readonly Guid _tenantId;

        public ProvisioningTenantService(Guid tenantId)
        {
            _tenantId = tenantId;
        }

        public Guid? GetTenantId() => _tenantId;
    }
}

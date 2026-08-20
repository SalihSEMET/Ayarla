using System.Text;
using Ayarla.Application.DTOs.Auth;
using Ayarla.Application.DTOs.Business;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Interfaces.Repositories;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Enums;
using NetTopologySuite.Geometries;

namespace Ayarla.Infrastructure.Services;

public class BusinessService : IBusinessService
{
    private readonly IIdentityRepository _identityRepository;
    private readonly IGenericRepository<Tenant> _tenantRepository;
    private readonly IGenericRepository<Business> _businessRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IAuthService _authService;

    public BusinessService(
        IIdentityRepository identityRepository,
        IGenericRepository<Tenant> tenantRepository,
        IGenericRepository<Business> businessRepository,
        IUnitOfWork unitOfWork,
        IAuthService authService)
    {
        _identityRepository = identityRepository;
        _tenantRepository = tenantRepository;
        _businessRepository = businessRepository;
        _unitOfWork = unitOfWork;
        _authService = authService;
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
        var timeZone = ResolveTimeZone(request.TimeZoneId);

        if (user is null)
        {
            user = new AppUser
            {
                FirstName = request.OwnerFirstName.Trim(),
                LastName = request.OwnerLastName.Trim(),
                Email = request.OwnerEmail.Trim(),
                NormalizedEmail = normalizedEmail,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.OwnerPassword)
            };
            var customerRole = UserRoleAssignment.Create(user.Id, UserRole.Customer);
            await _identityRepository.AddUserAsync(user);
            await _identityRepository.AddRoleAssignmentAsync(customerRole);
        }
        var ownerRole = UserRoleAssignment.Create(user.Id, UserRole.BusinessOwner, tenant.Id);
        var business = new Business
        {
            TenantId = tenant.Id,
            Tenant = tenant,
            OwnerId = user.Id,
            Name = request.BusinessName.Trim(),
            Category = request.Category.Trim(),
            Location = new Point(request.Longitude, request.Latitude) { SRID = 4326 },
            City = request.City.Trim(),
            District = request.District.Trim(),
            Neighborhood = request.Neighborhood.Trim(),
            Street = request.Street.Trim(),
            AddressDetail = request.AddressDetail.Trim(),
            TimeZoneId = timeZone.Id
        };

        await _tenantRepository.AddAsync(tenant);
        await _businessRepository.AddAsync(business);
        await _identityRepository.AddRoleAssignmentAsync(ownerRole);
        await _unitOfWork.SaveChangesAsync();

        return await _authService.CreateSessionAsync(user.Id, tenant.Id);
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

    private static TimeZoneInfo ResolveTimeZone(string timeZoneId)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId.Trim());
        }
        catch (TimeZoneNotFoundException exception)
        {
            throw new ArgumentException("Business time zone is invalid.", nameof(timeZoneId), exception);
        }
        catch (InvalidTimeZoneException exception)
        {
            throw new ArgumentException("Business time zone is invalid.", nameof(timeZoneId), exception);
        }
    }
}

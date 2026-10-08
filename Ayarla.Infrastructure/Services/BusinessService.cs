using System.Text;
using System.Security.Cryptography;
using Ayarla.Application.DTOs.Auth;
using Ayarla.Application.DTOs.Business;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Interfaces.Repositories;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using NetTopologySuite.Geometries;

namespace Ayarla.Infrastructure.Services;

public class BusinessService : IBusinessService
{
    private readonly IIdentityRepository _identityRepository;
    private readonly IGenericRepository<Tenant> _tenantRepository;
    private readonly IGenericRepository<Business> _businessRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IAuthService _authService;
    private readonly IBusinessLocationVerificationService _locationVerification;
    private readonly AppDbContext? _context;
    private readonly IAccountSecurityService? _security;

    public BusinessService(
        IIdentityRepository identityRepository,
        IGenericRepository<Tenant> tenantRepository,
        IGenericRepository<Business> businessRepository,
        IUnitOfWork unitOfWork,
        IAuthService authService,
        IBusinessLocationVerificationService locationVerification,
        AppDbContext? context = null, IAccountSecurityService? security = null)
    {
        _identityRepository = identityRepository;
        _tenantRepository = tenantRepository;
        _businessRepository = businessRepository;
        _unitOfWork = unitOfWork;
        _authService = authService;
        _locationVerification = locationVerification;
        _context = context;
        _security = security;
    }

    public async Task<AuthResponseDto> RegisterBusinessAsync(RegisterBusinessDto request)
    {
        if (!Ayarla.Domain.Marketplace.MarketplaceCatalog.IsCategory(request.Category))
            throw new RequestValidationException("Select a category from the marketplace catalog.");
        var context = _context ?? throw new InvalidOperationException("Transactional business registration is required.");
        var security = _security ?? throw new InvalidOperationException("Account security is required.");
        var verifiedLocation = _locationVerification.ReadApplicationBoundLocation(
            request.LocationVerificationToken,
            request.ApplicationId,
            request.OwnerEmail,
            request.ProvinceId,
            request.DistrictId,
            request.NeighborhoodId,
            request.Street,
            request.AddressDetail);
        var normalizedEmail = request.OwnerEmail.Trim().ToUpperInvariant();
        var user = await _identityRepository.FindUserByNormalizedEmailAsync(normalizedEmail);
        IReadOnlyList<UserRoleAssignment> existingAssignments = Array.Empty<UserRoleAssignment>();

        if (user is not null)
        {
            await security.VerifyLoginAsync(user, request.OwnerPassword, request.MfaCode, CancellationToken.None);

            existingAssignments = await _identityRepository.GetRoleAssignmentsAsync(user.Id);
            if (existingAssignments.All(assignment =>
                    assignment.Role != UserRole.Customer || assignment.TenantId is not null))
            {
                throw new ForbiddenException(
                    "Only a customer account can create a business through self-service registration.");
            }

            if (existingAssignments.Any(assignment => assignment.Role == UserRole.BusinessOwner))
            {
                throw new ConflictException("This user already owns a tenant.");
            }
        }

        var provedRevision = user?.SecurityRevision;
        await using var transaction = await context.Database.BeginTransactionAsync();
        if (user is not null)
        {
            await TrustOperationGuard.LockUsersAsync(context, user.Id);
            await context.Entry(user).ReloadAsync();
            if (user.SecurityRevision != provedRevision || !user.IsActive || user.IsTrustSuspended)
                throw new AuthenticationFailedException("Hesap değişti; yeniden giriş yap.");
            if (await context.UserRoleAssignments.IgnoreQueryFilters().AnyAsync(x => x.UserId == user.Id && x.Role == UserRole.BusinessOwner))
                throw new ConflictException("Bu kullanıcı zaten bir işletmenin sahibi.");
        }
        if (await context.ConsumedLocationProofs.AnyAsync(x => x.ApplicationId == request.ApplicationId || x.Nonce == verifiedLocation.Nonce))
            throw new ConflictException("Bu konum doğrulaması veya başvuru zaten kullanılmış.");
        var tenant = Tenant.Create(
            request.BusinessName,
            CreateTenantSlug(request.BusinessName));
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
            security.QueueInitialEmailVerification(user);
        }
        var ownerRole = UserRoleAssignment.Create(user.Id, UserRole.BusinessOwner, tenant.Id);
        var business = new Business
        {
            TenantId = tenant.Id,
            Tenant = tenant,
            OwnerId = user.Id,
            Name = request.BusinessName.Trim(),
            CategoryId = Ayarla.Domain.Marketplace.MarketplaceCatalog.ResolveCategory(request.Category),
            Category = Ayarla.Domain.Marketplace.MarketplaceCatalog.Categories.First(x => x.Id == Ayarla.Domain.Marketplace.MarketplaceCatalog.ResolveCategory(request.Category)).Label,
            Location = new Point(
                verifiedLocation.Longitude,
                verifiedLocation.Latitude) { SRID = 4326 },
            City = verifiedLocation.City,
            District = verifiedLocation.District,
            Neighborhood = verifiedLocation.Neighborhood,
            Street = request.Street.Trim(),
            AddressDetail = request.AddressDetail.Trim(),
            TimeZoneId = verifiedLocation.TimeZoneId
        };

        await _tenantRepository.AddAsync(tenant);
        await _businessRepository.AddAsync(business);
        await _identityRepository.AddRoleAssignmentAsync(ownerRole);
        context.ConsumedLocationProofs.Add(new ConsumedLocationProof
        {
            ApplicationId = request.ApplicationId, Nonce = verifiedLocation.Nonce, OwnerId = user.Id, BusinessId = business.Id,
            TokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(request.LocationVerificationToken)))
        });
        TrustOperationGuard.Audit(context, user.Id, tenant.Id, business.Id, "business.application-submitted",
            "Pending independent business verification; GPS is a separate proximity signal only.", DateTime.UtcNow);
        try { await _unitOfWork.SaveChangesAsync(); }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 })
        { throw new ConflictException("Başvuru, e-posta veya doğrulama belgesi zaten kullanılmış. Hesabına giriş yaparak durumunu kontrol et."); }
        // Persist the initial session before committing: no use of a completed SQL transaction,
        // and registration/proof consumption cannot commit without its session response.
        var response = await _authService.CreateSessionAsync(user.Id, tenant.Id);
        await transaction.CommitAsync();
        return response;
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

}

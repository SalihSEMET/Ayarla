using Ayarla.Application.DTOs.Auth;
using Ayarla.Application.DTOs.Business;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Interfaces.Repositories;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Enums;

namespace Ayarla.Infrastructure.Services;

public class BusinessService : IBusinessService
{
    private readonly IGenericRepository<AppUser> _userRepository;
    private readonly IGenericRepository<Business> _businessRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IJwtProvider _jwtProvider;
    public BusinessService(
        IGenericRepository<AppUser> userRepository,
        IGenericRepository<Business> businessRepository,
        IUnitOfWork unitOfWork,
        IJwtProvider jwtProvider
    )
    {
        _userRepository = userRepository;
        _businessRepository = businessRepository;
        _unitOfWork = unitOfWork;
        _jwtProvider = jwtProvider;
    }

    public async Task<AuthResponseDto> RegisterBusinessAsync(RegisterBusinessDto request)
    {
        var existingUser = await _userRepository.FindAsync(x => x.Email == request.OwnerEmail);
        if (existingUser.Any())
        {
            throw new Exception("This email address is already in use!");
        }
        
        var newTenantId = Guid.NewGuid();
        var tenantSchemaName = $"tenant_{newTenantId.ToString().Replace("-","").Substring(0,10)}";

        var newOwner = new AppUser
        {
            FirstName = request.OwnerFirstName,
            LastName = request.OwnerLastName,
            Email = request.OwnerEmail,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.OwnerPassword),
            Role = UserRole.BusinessOwner,
            TenantId = newTenantId
        };
        await _userRepository.AddAsync(newOwner);
        await _unitOfWork.SaveChangesAsync();

        var newBusiness = new Business
        {
            TenantId = newTenantId,
            OwnerId = newOwner.Id,
            Name = request.BusinessName,
            Category = request.Category,
            Latitude = request.Latitude,
            Longitude = request.Longitude
        };
        await _businessRepository.AddAsync(newBusiness);
        await _unitOfWork.SaveChangesAsync();

        var token = _jwtProvider.GenerateToken(
            newOwner.Id,
            newOwner.Email,
            newOwner.Role.ToString(),
            tenantSchemaName,
            newTenantId
        );
        return new AuthResponseDto
        {
            Token = token,
            Email = newOwner.Email,
            Role = newOwner.Role.ToString()
        };

    }
}
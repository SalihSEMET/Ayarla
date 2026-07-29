using Ayarla.Application.DTOs.Auth;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Interfaces.Repositories;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Entities.Shared;
using Microsoft.EntityFrameworkCore.Storage;

namespace Ayarla.Infrastructure.Services;

public class AuthService : IAuthService
{
    private readonly IGenericRepository<AppUser> _userRepository;
    private readonly IJwtProvider _jwtProvider;
    private readonly IUnitOfWork _unitOfWork;

    public AuthService(IGenericRepository<AppUser> userRepository , IJwtProvider jwtProvider , IUnitOfWork unitOfWork)
    {
        _userRepository = userRepository;
        _jwtProvider = jwtProvider;
        _unitOfWork = unitOfWork;
    }

    public async Task<AuthResponseDto> RegisterAsync(RegisterDto request)
    {
        var existingUsers = await _userRepository.FindAsync(x => x.Email == request.Email);
        if(existingUsers.Any())
        throw new Exception("This email address is already in use.");
        var newUser = new AppUser
        {
            FirstName = request.FirstName,
            LastName = request.LastName,
            Email = request.Email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
            Role = request.Role,
            TenantId = request.TenantId
        };
        await _userRepository.AddAsync(newUser);
        await _unitOfWork.SaveChangesAsync();

        var token = _jwtProvider.GenerateToken(newUser.Id,newUser.Email,newUser.Role.ToString(),null,newUser.TenantId);

        return new AuthResponseDto
        {
            Token = token,
            Email = newUser.Email,
            Role = newUser.Role.ToString()
        };
    }

    public async Task<AuthResponseDto> LoginAsync(LoginDto request)
    {
        var users = await _userRepository.FindAsync(u => u.Email == request.Email);
        var user = users.FirstOrDefault();

        if (user == null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
            throw new Exception("Email or password is incorrect.");

        string? tenantSchemaName = null;
        if (user.TenantId.HasValue)
        {
            tenantSchemaName = $"tenant_{user.TenantId.Value.ToString().Replace("-", "").Substring(0, 10)}";
        }
        var token = _jwtProvider.GenerateToken(
            user.Id, 
            user.Email, 
            user.Role.ToString(), 
            tenantSchemaName, 
            user.TenantId);

        return new AuthResponseDto
        {
            Token = token,
            Email = user.Email,
            Role = user.Role.ToString()
        };
    }

}
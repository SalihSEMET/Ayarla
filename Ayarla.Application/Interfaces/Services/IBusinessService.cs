using Ayarla.Application.DTOs.Auth;
using Ayarla.Application.DTOs.Business;

namespace Ayarla.Application.Interfaces.Services;

public interface IBusinessService
{
    Task<AuthResponseDto> RegisterBusinessAsync(RegisterBusinessDto request);
}
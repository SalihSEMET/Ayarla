using Ayarla.Application.DTOs.Business;

namespace Ayarla.Application.Interfaces.Services;

public interface IBusinessProfileManager
{
    Task<BusinessProfileDto> GetProfileAsync();
    Task ReplaceOpeningHoursAsync(UpdateBusinessOpeningHoursDto request);
}

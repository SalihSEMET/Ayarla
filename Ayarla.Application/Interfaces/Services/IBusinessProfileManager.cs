using Ayarla.Application.DTOs.Business;

namespace Ayarla.Application.Interfaces.Services;

public interface IBusinessProfileManager
{
    Task ReplaceOpeningHoursAsync(UpdateBusinessOpeningHoursDto request);
}

using Ayarla.Application.DTOs.BusinessLocation;
using Ayarla.Application.Models.BusinessLocation;

namespace Ayarla.Application.Interfaces.Services;

public interface IBusinessLocationVerificationService
{
    Task<BusinessLocationVerificationDto> VerifyAsync(
        VerifyBusinessLocationDto request,
        CancellationToken cancellationToken = default);

    VerifiedBusinessLocation ReadVerifiedLocation(
        string verificationToken,
        int provinceId,
        int districtId,
        int neighborhoodId,
        string street,
        string addressDetail);
}

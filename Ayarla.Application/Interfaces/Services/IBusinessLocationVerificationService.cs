using Ayarla.Application.DTOs.BusinessLocation;
using Ayarla.Application.Models.BusinessLocation;

namespace Ayarla.Application.Interfaces.Services;

public interface IBusinessLocationVerificationService
{
    VerifiedBusinessLocation ReadApplicationBoundLocation(string token, Guid applicationId, string ownerEmail,
        int provinceId, int districtId, int neighborhoodId, string street, string addressDetail) =>
        throw new InvalidOperationException("Application-bound location verification is required.");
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

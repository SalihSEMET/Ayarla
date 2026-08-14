using Ayarla.Application.DTOs.Review;

namespace Ayarla.Application.Interfaces.Services;

public interface IReviewManager
{
    Task<bool> CreateReviewAsync(Guid customerId, CreateReviewDto request);
    Task<List<ReviewDto>> GetTenantReviewsAsync(Guid tenantId);
}
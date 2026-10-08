using Ayarla.Application.DTOs.Review;
using Ayarla.Application.DTOs.Common;

namespace Ayarla.Application.Interfaces.Services;

public interface IReviewManager
{
    Task<bool> CreateReviewAsync(Guid customerId, CreateReviewDto request);
    Task<List<ReviewDto>> GetBusinessReviewsAsync(Guid businessId);
    Task<CursorPageDto<ReviewDto>> GetBusinessReviewsPageAsync(Guid businessId,
        CursorPageRequestDto request, CancellationToken cancellationToken = default);
}

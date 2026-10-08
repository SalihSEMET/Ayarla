using Ayarla.Application.DTOs.Discovery;

namespace Ayarla.Application.Interfaces.Services;

public interface IMarketplaceManager
{
    Task<MarketplaceProfileDto> GetProfileAsync(Guid actor, CancellationToken ct);
    Task UpdateProfileAsync(Guid actor, UpdateMarketplaceProfileDto request, CancellationToken ct);
    Task UpdateBiographyAsync(Guid actor, Guid employee, UpdateBiographyDto request, CancellationToken ct);
    Task UpdateServiceDescriptionAsync(Guid actor, Guid service, UpdateServiceDescriptionDto request, CancellationToken ct);
    Task<MediaItemDto> UploadAsync(Guid actor, UploadMediaDto request, CancellationToken ct);
    Task RemoveMediaAsync(Guid actor, Guid id, CancellationToken ct);
    Task<MediaContentDto> ReadMediaAsync(Guid id, CancellationToken ct);
    Task<CustomerLibraryDto> GetLibraryAsync(Guid customer, CancellationToken ct);
    Task BookmarkAsync(Guid customer, Guid business, bool? favorite, CancellationToken ct);
    Task<Guid> SaveSearchAsync(Guid customer, SaveSearchDto request, CancellationToken ct);
    Task DeleteSearchAsync(Guid customer, Guid id, CancellationToken ct);
    Task<Guid> JoinWaitlistAsync(Guid customer, WaitlistRequestDto request, CancellationToken ct);
    Task CancelWaitlistAsync(Guid customer, Guid id, CancellationToken ct);
}

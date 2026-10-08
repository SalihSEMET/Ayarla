using System.ComponentModel.DataAnnotations;

namespace Ayarla.Application.DTOs.Discovery;

public sealed record MarketplaceProfileDto(Guid BusinessId, string CategoryId, string Description, string? Phone,
    string? WebsiteUrl, string? InstagramUrl, string[] Amenities, IReadOnlyList<MediaItemDto> Media,
    IReadOnlyList<MarketplaceEmployeeDto> Employees);
public sealed record MarketplaceEmployeeDto(Guid Id, string Name, string Biography, IReadOnlyList<MarketplaceServiceDto> Services);
public sealed record MarketplaceServiceDto(Guid Id, string Name, string Description);
public sealed record UpdateMarketplaceProfileDto([Required, MaxLength(40)] string CategoryId,
    [Required(AllowEmptyStrings = true), MaxLength(3000)] string Description, [MaxLength(30)] string? Phone,
    [MaxLength(500)] string? WebsiteUrl, [MaxLength(500)] string? InstagramUrl, string[] Amenities);
public sealed record UpdateBiographyDto([Required(AllowEmptyStrings = true), MaxLength(1500)] string Biography);
public sealed record UpdateServiceDescriptionDto([Required(AllowEmptyStrings = true), MaxLength(1500)] string Description);
public sealed record MediaItemDto(Guid Id, string Kind, Guid? EmployeeId, string Url);
public sealed record UploadMediaDto([Required, MaxLength(20)] string Kind, Guid? EmployeeId,
    [Required, MaxLength(2800000)] string Base64);
public sealed record MediaContentDto(byte[] Content, string ContentType);
public sealed record CustomerLibraryDto(IReadOnlyList<PublicBusinessDto> Favorites, IReadOnlyList<PublicBusinessDto> Recent,
    IReadOnlyList<SavedSearchDto> Searches, IReadOnlyList<WaitlistDto> Waitlist);
public sealed record SavedSearchDto(Guid Id, string Name, BusinessSearchRequestDto Filters);
public sealed record SaveSearchDto([Required, MaxLength(80)] string Name, BusinessSearchRequestDto Filters);
public sealed record WaitlistRequestDto(Guid BusinessId, Guid EmployeeId, Guid ServiceId, DateOnly Date);
public sealed record WaitlistDto(Guid Id, Guid BusinessId, Guid EmployeeId, Guid ServiceId, DateOnly Date, int Status, string BusinessName, string ServiceName);

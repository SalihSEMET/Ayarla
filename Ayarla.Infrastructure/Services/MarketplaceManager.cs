using System.Text.Json;
using System.Text.RegularExpressions;
using Ayarla.Application.DTOs.Discovery;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Enums;
using Ayarla.Domain.Marketplace;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace Ayarla.Infrastructure.Services;

public sealed class MarketplaceManager(AppDbContext db, TimeProvider clock, IAppointmentManager appointments) : IMarketplaceManager
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private IQueryable<Business> Published => db.Businesses.Where(x => x.VerificationStatus == BusinessVerificationStatus.Verified &&
        x.Tenant.IsActive && x.Owner.IsActive && !x.Owner.IsTrustSuspended);
    private async Task<Ayarla.Application.DTOs.Business.StaffOperationsAccessDto> Owner(Guid actor, CancellationToken ct) =>
        await BusinessOperationsAccess.RequireAsync(db, actor, BusinessPermission.None, ct, ownerOnly: true);
    public async Task<MarketplaceProfileDto> GetProfileAsync(Guid actor, CancellationToken ct)
    {
        var access = await Owner(actor, ct);
        var b = await db.Businesses.AsNoTracking().SingleAsync(x => x.Id == access.BusinessId, ct);
        var media = await db.MarketplaceMedia.AsNoTracking().Where(x => x.TenantId == access.TenantId && x.BusinessId == b.Id && x.IsActive)
            .Select(x => new MediaItemDto(x.Id, x.Kind, x.EmployeeId, "/api/marketplace/media/" + x.Id)).ToListAsync(ct);
        var employees = await db.Employees.AsNoTracking().Where(x => x.TenantId == access.TenantId)
            .Select(x => new { x.Id, Name = x.User.FirstName + " " + x.User.LastName, x.Biography }).ToListAsync(ct);
        var services = await db.EmployeeServices.AsNoTracking().Where(x => x.TenantId == access.TenantId)
            .Select(x => new { x.Id, x.EmployeeId, x.ServiceName, x.Description }).ToListAsync(ct);
        return new(b.Id, b.CategoryId, b.Description, b.Phone, b.WebsiteUrl, b.InstagramUrl,
            b.Amenities.Split(',', StringSplitOptions.RemoveEmptyEntries), media, employees.Select(x => new MarketplaceEmployeeDto(
                x.Id, x.Name, x.Biography, services.Where(s => s.EmployeeId == x.Id).Select(s => new MarketplaceServiceDto(s.Id, s.ServiceName, s.Description)).ToArray())).ToArray());
    }
    public async Task UpdateProfileAsync(Guid actor, UpdateMarketplaceProfileDto r, CancellationToken ct)
    {
        if (!MarketplaceCatalog.IsCategory(r.CategoryId) || r.Description is null || r.Description.Length > 3000 ||
            r.Amenities is null || r.Amenities.Length > 5 || r.Amenities.Any(x => !MarketplaceCatalog.Amenities.Any(a => a.Id == x)))
            throw new RequestValidationException("Invalid profile category, description or amenities.");
        if (r.Phone is not null && (r.Phone.Length > 30 || !Regex.IsMatch(r.Phone, @"^[+\d\s().-]*$"))) throw new RequestValidationException("Invalid contact phone.");
        var website = SafeLink(r.WebsiteUrl); var instagram = SafeLink(r.InstagramUrl);
        if (instagram is not null && new Uri(instagram).Host is not ("instagram.com" or "www.instagram.com")) throw new RequestValidationException("Use an instagram.com profile URL.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var access = await Owner(actor, ct);
        await BusinessBookingLock.AcquireByTenantAsync(db, access.TenantId); await Owner(actor, ct);
        var b = await db.Businesses.SingleAsync(x => x.Id == access.BusinessId, ct);
        b.CategoryId = r.CategoryId; b.Category = MarketplaceCatalog.Categories.First(x => x.Id == r.CategoryId).Label;
        b.Description = r.Description.Trim(); b.Phone = string.IsNullOrWhiteSpace(r.Phone) ? null : r.Phone.Trim();
        b.WebsiteUrl = website; b.InstagramUrl = instagram; b.Amenities = string.Join(',', r.Amenities.Distinct()); b.UpdatedAt = Now;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
    public async Task UpdateBiographyAsync(Guid actor, Guid employee, UpdateBiographyDto r, CancellationToken ct)
    {
        if (r.Biography is null || r.Biography.Length > 1500) throw new RequestValidationException("Biography exceeds 1500 characters.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var access = await Owner(actor, ct); await BusinessBookingLock.AcquireByTenantAsync(db, access.TenantId); await Owner(actor, ct);
        var row = await db.Employees.SingleOrDefaultAsync(x => x.Id == employee && x.TenantId == access.TenantId, ct) ?? throw new ResourceNotFoundException("Employee not found.");
        row.Biography = r.Biography.Trim(); row.UpdatedAt = Now; await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
    public async Task UpdateServiceDescriptionAsync(Guid actor, Guid service, UpdateServiceDescriptionDto r, CancellationToken ct)
    {
        if (r.Description is null || r.Description.Length > 1500) throw new RequestValidationException("Description exceeds 1500 characters.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var access = await Owner(actor, ct); await BusinessBookingLock.AcquireByTenantAsync(db, access.TenantId); await Owner(actor, ct);
        var row = await db.EmployeeServices.SingleOrDefaultAsync(x => x.Id == service && x.TenantId == access.TenantId, ct) ?? throw new ResourceNotFoundException("Service not found.");
        row.Description = r.Description.Trim(); row.UpdatedAt = Now; await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
    public async Task<MediaItemDto> UploadAsync(Guid actor, UploadMediaDto r, CancellationToken ct)
    {
        await Owner(actor, ct); // Reject unauthorized callers before decoding any bytes.
        if (r.Kind is not ("logo" or "cover" or "gallery" or "employee") || (r.Kind == "employee") != r.EmployeeId.HasValue ||
            r.Base64 is null || r.Base64.Length > 2800000) throw new RequestValidationException("Invalid image kind or payload.");
        byte[] input;
        try { input = Convert.FromBase64String(r.Base64); }
        catch (FormatException) { throw new RequestValidationException("Invalid image data."); }
        var content = SanitizeImage(input);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var access = await Owner(actor, ct); await BusinessBookingLock.AcquireByTenantAsync(db, access.TenantId); await Owner(actor, ct);
        if (r.EmployeeId.HasValue && !await db.Employees.AnyAsync(x => x.Id == r.EmployeeId, ct)) throw new ResourceNotFoundException("Employee not found.");
        var existing = await db.MarketplaceMedia.Where(x => x.TenantId == access.TenantId && x.IsActive)
            .Select(x => new { x.Id, x.Kind, x.EmployeeId, Size = x.Content.Length }).ToListAsync(ct);
        if (r.Kind == "gallery" && existing.Count(x => x.Kind == "gallery") >= 6) throw new ConflictException("The gallery limit is six images.");
        if (existing.Where(x => r.Kind == "gallery" || x.Kind != r.Kind || x.EmployeeId != r.EmployeeId).Sum(x => (long)x.Size) + content.Length > 32 * 1024 * 1024)
            throw new ConflictException("Business media quota is 32 MiB. Remove an image first.");
        if (r.Kind != "gallery") await db.MarketplaceMedia.Where(x => x.TenantId == access.TenantId && x.Kind == r.Kind && x.EmployeeId == r.EmployeeId).ExecuteDeleteAsync(ct);
        var media = new MarketplaceMedia { TenantId = access.TenantId, BusinessId = access.BusinessId, EmployeeId = r.EmployeeId, Kind = r.Kind,
            Content = content, CreatedAt = Now };
        db.MarketplaceMedia.Add(media);
        if (r.Kind == "logo") (await db.Businesses.SingleAsync(x => x.Id == access.BusinessId, ct)).LogoUrl = "/api/marketplace/media/" + media.Id;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return new(media.Id, media.Kind, media.EmployeeId, "/api/marketplace/media/" + media.Id);
    }
    public async Task RemoveMediaAsync(Guid actor, Guid id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var access = await Owner(actor, ct); await BusinessBookingLock.AcquireByTenantAsync(db, access.TenantId); await Owner(actor, ct);
        var media = await db.MarketplaceMedia.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == access.TenantId, ct)
            ?? throw new ResourceNotFoundException("Image not found.");
        if (media.Kind == "logo") (await db.Businesses.SingleAsync(x => x.Id == access.BusinessId, ct)).LogoUrl = null;
        db.MarketplaceMedia.Remove(media); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
    public async Task<MediaContentDto> ReadMediaAsync(Guid id, CancellationToken ct)
    {
        if (db.DemoWorkspace?.Enabled == true)
        {
            // Authorize the visitor's metadata before reading immutable shared bytes.
            var media = await (from m in db.MarketplaceMedia.AsNoTracking()
                join b in Published.AsNoTracking() on m.BusinessId equals b.Id
                where m.Id == id && m.IsActive && m.TenantId == b.TenantId &&
                    (m.EmployeeId == null || db.Employees.IgnoreQueryFilters().Any(e =>
                        e.Id == m.EmployeeId && e.TenantId == m.TenantId && e.IsActive && e.User.IsActive && !e.User.IsTrustSuspended))
                select new { m.Content, m.ContentType, Baseline = EF.Property<Guid?>(m, "BaselineContentId") }).SingleOrDefaultAsync(ct)
                ?? throw new ResourceNotFoundException("Image not found.");
            var content = media.Baseline.HasValue
                ? await db.DemoMediaBlobs.AsNoTracking().Where(x => x.Id == media.Baseline.Value).Select(x => x.Content).SingleAsync(ct)
                : media.Content;
            return new(content, media.ContentType);
        }
        // Public byte endpoint only serves verified live businesses and live employee profiles.
        var row = await (from m in db.MarketplaceMedia.AsNoTracking()
            join b in Published.AsNoTracking() on m.BusinessId equals b.Id
            where m.Id == id && m.IsActive && m.TenantId == b.TenantId && (m.EmployeeId == null || db.Employees.IgnoreQueryFilters().Any(e =>
                e.TenantId == m.TenantId && e.Id == m.EmployeeId && e.IsActive && e.User.IsActive && !e.User.IsTrustSuspended))
            select new MediaContentDto(m.Content, m.ContentType)).SingleOrDefaultAsync(ct);
        return row ?? throw new ResourceNotFoundException("Image not found.");
    }
    public async Task<CustomerLibraryDto> GetLibraryAsync(Guid customer, CancellationToken ct)
    {
        await RequireCustomer(customer, ct);
        var marks = await db.CustomerBusinessBookmarks.AsNoTracking().Where(x => x.UserId == customer).ToListAsync(ct);
        var ids = marks.Select(x => x.BusinessId).ToArray();
        var businesses = await Published.AsNoTracking().Where(x => ids.Contains(x.Id)).Select(x => new PublicBusinessDto {
            BusinessId = x.Id, BusinessName = x.Name, Category = x.Category, City = x.City, District = x.District, Neighborhood = x.Neighborhood,
            LogoUrl = x.LogoUrl, Latitude = x.Location.Y, Longitude = x.Location.X, AverageRating = x.AverageRating, ReviewCount = x.ReviewCount }).ToListAsync(ct);
        IReadOnlyList<PublicBusinessDto> Match(IEnumerable<CustomerBusinessBookmark> rows) => rows.Select(x => businesses.FirstOrDefault(b => b.BusinessId == x.BusinessId)).OfType<PublicBusinessDto>().ToArray();
        var searches = await db.CustomerSavedSearches.AsNoTracking().Where(x => x.UserId == customer).OrderByDescending(x => x.CreatedAt).ToListAsync(ct);
        var waitlist = await (from w in db.SlotWaitlistEntries.AsNoTracking()
            join b in Published on w.BusinessId equals b.Id
            join s in db.EmployeeServices.IgnoreQueryFilters() on new { w.TenantId, Id = w.ServiceId } equals new { s.TenantId, s.Id }
            where w.CustomerId == customer && w.Status <= 2 && w.ExpiresAtUtc > Now
            orderby w.Date
            select new WaitlistDto(w.Id, w.BusinessId, w.EmployeeId, w.ServiceId, w.Date, w.Status, b.Name, s.ServiceName)).ToListAsync(ct);
        return new(Match(marks.Where(x => x.IsFavorite).OrderByDescending(x => x.UpdatedAt ?? x.CreatedAt)),
            Match(marks.Where(x => x.ViewedAtUtc != null).OrderByDescending(x => x.ViewedAtUtc).Take(30)),
            searches.Select(x => new SavedSearchDto(x.Id, x.Name, JsonSerializer.Deserialize<BusinessSearchRequestDto>(x.FiltersJson)!)).ToArray(), waitlist);
    }
    public async Task BookmarkAsync(Guid customer, Guid business, bool? favorite, CancellationToken ct)
    {
        await RequireCustomer(customer, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct); await CustomerBookingLock.AcquireAsync(db, customer, ct);
        if (favorite != false && !await Published.AnyAsync(x => x.Id == business, ct)) throw new ResourceNotFoundException("Business not found.");
        var row = await db.CustomerBusinessBookmarks.SingleOrDefaultAsync(x => x.UserId == customer && x.BusinessId == business, ct);
        if (row is null && favorite == false) { await tx.CommitAsync(ct); return; }
        if (favorite == true && (row is null || !row.IsFavorite) && await db.CustomerBusinessBookmarks.CountAsync(x => x.UserId == customer && x.IsFavorite && Published.Any(b => b.Id == x.BusinessId), ct) >= 100)
            throw new ConflictException("At most 100 favorites are allowed.");
        if (row is null) { row = new() { UserId = customer, BusinessId = business, CreatedAt = Now }; db.CustomerBusinessBookmarks.Add(row); }
        if (favorite.HasValue) row.IsFavorite = favorite.Value; else row.ViewedAtUtc = Now;
        row.UpdatedAt = Now;
        // Bound recent history without deleting favorites.
        var older = await db.CustomerBusinessBookmarks.Where(x => x.UserId == customer && x.BusinessId != business && !x.IsFavorite)
            .OrderByDescending(x => x.ViewedAtUtc).Skip(29).ToListAsync(ct);
        db.CustomerBusinessBookmarks.RemoveRange(older);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
    public async Task<Guid> SaveSearchAsync(Guid customer, SaveSearchDto r, CancellationToken ct)
    {
        await RequireCustomer(customer, ct);
        if (string.IsNullOrWhiteSpace(r.Name) || r.Name.Trim().Length > 80 || r.Filters is null) throw new RequestValidationException("A search name and filters are required.");
        DiscoveryManager.ValidateSearchRequest(r.Filters);
        // Do not persist device coordinates. These are reacquired only on explicit user action.
        var filters = new BusinessSearchRequestDto { Search = r.Filters.Search, CategoryId = r.Filters.CategoryId,
            City = r.Filters.City, District = r.Filters.District, MinimumRating = r.Filters.MinimumRating,
            Sort = r.Filters.Sort == BusinessSortOption.Distance ? BusinessSortOption.Recommended : r.Filters.Sort,
            OpenNow = r.Filters.OpenNow && !string.IsNullOrWhiteSpace(r.Filters.City), PageSize = 12 };
        await using var tx = await db.Database.BeginTransactionAsync(ct); await CustomerBookingLock.AcquireAsync(db, customer, ct);
        var existing = await db.CustomerSavedSearches.SingleOrDefaultAsync(x => x.UserId == customer && x.Name == r.Name.Trim(), ct);
        if (existing is null && await db.CustomerSavedSearches.CountAsync(x => x.UserId == customer, ct) >= 20) throw new ConflictException("At most 20 saved searches are allowed.");
        var row = existing ?? new CustomerSavedSearch { UserId = customer, Name = r.Name.Trim(), CreatedAt = Now };
        if (existing is null) db.CustomerSavedSearches.Add(row);
        row.FiltersJson = JsonSerializer.Serialize(filters); row.UpdatedAt = Now;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return row.Id;
    }
    public async Task DeleteSearchAsync(Guid customer, Guid id, CancellationToken ct)
    {
        await RequireCustomer(customer, ct);
        await db.CustomerSavedSearches.Where(x => x.UserId == customer && x.Id == id).ExecuteDeleteAsync(ct);
    }
    public async Task<Guid> JoinWaitlistAsync(Guid customer, WaitlistRequestDto r, CancellationToken ct)
    {
        await RequireCustomer(customer, ct);
        var b = await Published.AsNoTracking().SingleOrDefaultAsync(x => x.Id == r.BusinessId, ct) ?? throw new ResourceNotFoundException("Business not found.");
        var zone = TimeZoneInfo.FindSystemTimeZoneById(b.TimeZoneId); var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(Now, zone));
        if (r.Date < today || r.Date > today.AddDays(90)) throw new RequestValidationException("Select a date in the next 90 days.");
        // Reuse the same public slot/service/buffer/exception rules, not a parallel availability model.
        var slots = await appointments.GetAvailableTimeSlotsAsync(r.BusinessId, r.EmployeeId, r.ServiceId, r.Date);
        await using var tx = await db.Database.BeginTransactionAsync(ct); await CustomerBookingLock.AcquireAsync(db, customer, ct);
        var existing = await db.SlotWaitlistEntries.SingleOrDefaultAsync(x => x.CustomerId == customer && x.ServiceId == r.ServiceId && x.Date == r.Date && x.Status == 1, ct);
        if (existing is not null) { await tx.CommitAsync(ct); return existing.Id; }
        if (slots.Count > 0) throw new ConflictException("There are available times. Choose a time instead of joining the waitlist.");
        if (await db.SlotWaitlistEntries.CountAsync(x => x.CustomerId == customer && x.Status == 1 && x.ExpiresAtUtc > Now, ct) >= 20)
            throw new ConflictException("At most 20 active waitlist requests are allowed.");
        var row = new SlotWaitlistEntry { CustomerId = customer, BusinessId = b.Id, TenantId = b.TenantId, EmployeeId = r.EmployeeId,
            ServiceId = r.ServiceId, Date = r.Date, ExpiresAtUtc = BusinessOperationsManager.LocalUtc(r.Date.AddDays(1), TimeOnly.MinValue, zone), CreatedAt = Now };
        db.SlotWaitlistEntries.Add(row); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return row.Id;
    }
    public async Task CancelWaitlistAsync(Guid customer, Guid id, CancellationToken ct)
    {
        await RequireCustomer(customer, ct);
        await db.SlotWaitlistEntries.Where(x => x.CustomerId == customer && x.Id == id && x.Status <= 2)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, 3).SetProperty(x => x.UpdatedAt, Now), ct);
    }
    private async Task RequireCustomer(Guid customer, CancellationToken ct)
    {
        if (!await db.UserRoleAssignments.AnyAsync(x => x.UserId == customer && x.Role == UserRole.Customer && x.TenantId == null &&
            x.User.IsActive && !x.User.IsTrustSuspended, ct)) throw new ForbiddenException("An active customer account is required.");
    }
    internal static string? SafeLink(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (value.Length > 500 || !Uri.TryCreate(value.Trim(), UriKind.Absolute, out var url) || url.Scheme != "https" ||
            !string.IsNullOrEmpty(url.UserInfo) || url.IsLoopback || Uri.CheckHostName(url.Host) != UriHostNameType.Dns)
            throw new RequestValidationException("Use a public HTTPS URL without credentials.");
        return url.AbsoluteUri;
    }
    internal static byte[] SanitizeImage(byte[] input)
    {
        if (input.Length is < 16 or > 2097152) throw new RequestValidationException("Select a JPEG or PNG up to 2 MiB.");
        using var data = SKData.CreateCopy(input);
        using var codec = SKCodec.Create(data);
        if (codec is null || codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png) ||
            codec.Info.Width is < 1 or > 4096 || codec.Info.Height is < 1 or > 4096 || (long)codec.Info.Width * codec.Info.Height > 12000000)
            throw new RequestValidationException("Use a valid JPEG/PNG no larger than 4096 pixels and 12 megapixels.");
        using var bitmap = new SKBitmap(new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) != SKCodecResult.Success) throw new RequestValidationException("The image is incomplete or invalid.");
        var w = bitmap.Width; var h = bitmap.Height; var origin = (int)codec.EncodedOrigin;
        var swap = origin >= 5; var targetW = swap ? h : w; var targetH = swap ? w : h;
        var scale = Math.Min(1d, 1600d / Math.Max(targetW, targetH));
        using var surface = SKSurface.Create(new SKImageInfo(Math.Max(1, (int)(targetW * scale)), Math.Max(1, (int)(targetH * scale))));
        surface.Canvas.Clear(SKColors.White); surface.Canvas.Scale((float)scale);
        var matrix = origin switch {
            2 => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1), 3 => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
            4 => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1), 5 => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            6 => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1), 7 => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
            8 => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1), _ => SKMatrix.Identity };
        surface.Canvas.Concat(matrix);
        using var decoded = SKImage.FromBitmap(bitmap); surface.Canvas.DrawImage(decoded, 0, 0, new SKSamplingOptions(SKFilterMode.Linear));
        // A new raster + encoder copies pixels only, not EXIF/GPS/XMP or caller-supplied chunks.
        using var sanitized = surface.Snapshot(); using var encoded = sanitized.Encode(SKEncodedImageFormat.Jpeg, 85);
        if (encoded is null || encoded.Size > 2097152) throw new RequestValidationException("The sanitized image exceeds 2 MiB.");
        return encoded.ToArray();
    }
}

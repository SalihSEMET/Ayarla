using Ayarla.Application.DTOs.Discovery;
using Ayarla.Application.Interfaces.Services;
using Ayarla.WebAPI.Authentication;
using Ayarla.WebAPI.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Ayarla.WebAPI.Controllers;

[ApiController, Route("api/marketplace")]
public sealed class MarketplaceController(IMarketplaceManager manager, IDiscoveryManager discovery) : ControllerBase
{
    [AllowAnonymous, HttpGet("media/{id:guid}"), EnableRateLimiting(RateLimitPolicies.Discovery)]
    public async Task<IActionResult> Media(Guid id, CancellationToken ct)
    {
        var image = await manager.ReadMediaAsync(id, ct);
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Content-Security-Policy"] = "default-src 'none'; sandbox";
        Response.Headers.CacheControl = "no-store"; // A later suspension/removal must not leave a reusable public response.
        return File(image.Content, image.ContentType);
    }
    [Authorize(Policy = AuthorizationPolicies.BusinessOwner), HttpGet("profile")]
    public async Task<IActionResult> Profile(CancellationToken ct) => Ok(await manager.GetProfileAsync(User.GetRequiredUserId(), ct));
    [Authorize(Policy = AuthorizationPolicies.BusinessOwner), HttpPut("profile")]
    public async Task<IActionResult> Profile(UpdateMarketplaceProfileDto r, CancellationToken ct) { await manager.UpdateProfileAsync(User.GetRequiredUserId(), r, ct); return NoContent(); }
    [Authorize(Policy = AuthorizationPolicies.BusinessOwner), HttpPut("employees/{id:guid}/biography")]
    public async Task<IActionResult> Biography(Guid id, UpdateBiographyDto r, CancellationToken ct) { await manager.UpdateBiographyAsync(User.GetRequiredUserId(), id, r, ct); return NoContent(); }
    [Authorize(Policy = AuthorizationPolicies.BusinessOwner), HttpPut("services/{id:guid}/description")]
    public async Task<IActionResult> Description(Guid id, UpdateServiceDescriptionDto r, CancellationToken ct) { await manager.UpdateServiceDescriptionAsync(User.GetRequiredUserId(), id, r, ct); return NoContent(); }
    [Authorize(Policy = AuthorizationPolicies.BusinessOwner), HttpPost("media"), RequestSizeLimit(3000000), EnableRateLimiting(RateLimitPolicies.MediaUpload)]
    public async Task<IActionResult> Upload(UploadMediaDto r, CancellationToken ct) => Ok(await manager.UploadAsync(User.GetRequiredUserId(), r, ct));
    [Authorize(Policy = AuthorizationPolicies.BusinessOwner), HttpDelete("media/{id:guid}")]
    public async Task<IActionResult> Remove(Guid id, CancellationToken ct) { await manager.RemoveMediaAsync(User.GetRequiredUserId(), id, ct); return NoContent(); }
    [Authorize(Policy = AuthorizationPolicies.Customer), HttpGet("library")]
    public async Task<IActionResult> Library(CancellationToken ct) => Ok(await manager.GetLibraryAsync(User.GetRequiredUserId(), ct));
    [Authorize(Policy = AuthorizationPolicies.Customer), HttpGet("favorites"), EnableRateLimiting(RateLimitPolicies.Discovery)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Favorites([FromQuery] BusinessSearchRequestDto request, CancellationToken ct) =>
        Ok(await discovery.SearchFavoriteBusinessesAsync(User.GetRequiredUserId(), request, ct));
    [Authorize(Policy = AuthorizationPolicies.Customer), HttpPut("favorites/{business:guid}")]
    public async Task<IActionResult> Favorite(Guid business, [FromBody] bool favorite, CancellationToken ct) { await manager.BookmarkAsync(User.GetRequiredUserId(), business, favorite, ct); return NoContent(); }
    [Authorize(Policy = AuthorizationPolicies.Customer), HttpPut("recent/{business:guid}")]
    public async Task<IActionResult> Viewed(Guid business, CancellationToken ct) { await manager.BookmarkAsync(User.GetRequiredUserId(), business, null, ct); return NoContent(); }
    [Authorize(Policy = AuthorizationPolicies.Customer), HttpPost("searches")]
    public async Task<IActionResult> Search(SaveSearchDto r, CancellationToken ct) => Ok(new { id = await manager.SaveSearchAsync(User.GetRequiredUserId(), r, ct) });
    [Authorize(Policy = AuthorizationPolicies.Customer), HttpDelete("searches/{id:guid}")]
    public async Task<IActionResult> DeleteSearch(Guid id, CancellationToken ct) { await manager.DeleteSearchAsync(User.GetRequiredUserId(), id, ct); return NoContent(); }
    [Authorize(Policy = AuthorizationPolicies.Customer), HttpPost("waitlist")]
    public async Task<IActionResult> Waitlist(WaitlistRequestDto r, CancellationToken ct) => Ok(new { id = await manager.JoinWaitlistAsync(User.GetRequiredUserId(), r, ct) });
    [Authorize(Policy = AuthorizationPolicies.Customer), HttpDelete("waitlist/{id:guid}")]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken ct) { await manager.CancelWaitlistAsync(User.GetRequiredUserId(), id, ct); return NoContent(); }
}

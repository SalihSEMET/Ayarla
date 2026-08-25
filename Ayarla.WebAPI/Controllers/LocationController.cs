using Ayarla.Application.DTOs.BusinessLocation;
using Ayarla.Application.Interfaces.Services;
using Ayarla.WebAPI.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Ayarla.WebAPI.Controllers;

[AllowAnonymous]
[ApiController]
[Route("api/locations")]
[EnableRateLimiting(RateLimitPolicies.Identity)]
public sealed class LocationController : ControllerBase
{
    private readonly IBusinessAddressCatalog _addressCatalog;
    private readonly IBusinessLocationVerificationService _locationVerification;
    private readonly ILogger<LocationController> _logger;

    public LocationController(
        IBusinessAddressCatalog addressCatalog,
        IBusinessLocationVerificationService locationVerification,
        ILogger<LocationController> logger)
    {
        _addressCatalog = addressCatalog;
        _locationVerification = locationVerification;
        _logger = logger;
    }

    [HttpGet("provinces")]
    public Task<IActionResult> GetProvinces(CancellationToken cancellationToken) =>
        ExecuteCatalogAsync(() => _addressCatalog.GetProvincesAsync(cancellationToken));

    [HttpGet("provinces/{provinceId:int}/districts")]
    public Task<IActionResult> GetDistricts(
        int provinceId,
        CancellationToken cancellationToken) =>
        ExecuteCatalogAsync(() => _addressCatalog.GetDistrictsAsync(
            provinceId,
            cancellationToken));

    [HttpGet("districts/{districtId:int}/neighborhoods")]
    public Task<IActionResult> GetNeighborhoods(
        int districtId,
        CancellationToken cancellationToken) =>
        ExecuteCatalogAsync(() => _addressCatalog.GetNeighborhoodsAsync(
            districtId,
            cancellationToken));

    [HttpPost("verify-business")]
    public async Task<IActionResult> VerifyBusiness(
        [FromBody] VerifyBusinessLocationDto request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _locationVerification.VerifyAsync(request, cancellationToken));
        }
        catch (Exception exception) when (
            exception is ArgumentException or InvalidOperationException)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (HttpRequestException exception)
        {
            _logger.LogWarning(exception, "Business location verification provider failed.");
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                new { message = "Adres doğrulama servisine şu anda ulaşılamıyor. Lütfen tekrar dene." });
        }
    }

    private async Task<IActionResult> ExecuteCatalogAsync<T>(Func<Task<T>> operation)
    {
        try
        {
            return Ok(await operation());
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (HttpRequestException exception)
        {
            _logger.LogWarning(exception, "Business address catalog provider failed.");
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                new { message = "Adres listesi şu anda yüklenemiyor. Lütfen tekrar dene." });
        }
    }
}

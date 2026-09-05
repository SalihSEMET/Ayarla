using Ayarla.Application.DTOs.BusinessLocation;
using Ayarla.Application.Exceptions;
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
        catch (HttpRequestException exception)
        {
            _logger.LogWarning(exception, "Business location verification provider failed.");
            throw new ExternalDependencyException(
                "Adres doğrulama servisine şu anda ulaşılamıyor. Lütfen tekrar dene.",
                exception);
        }
    }

    private async Task<IActionResult> ExecuteCatalogAsync<T>(Func<Task<T>> operation)
    {
        try
        {
            return Ok(await operation());
        }
        catch (HttpRequestException exception)
        {
            _logger.LogWarning(exception, "Business address catalog provider failed.");
            throw new ExternalDependencyException(
                "Adres listesi şu anda yüklenemiyor. Lütfen tekrar dene.",
                exception);
        }
    }
}

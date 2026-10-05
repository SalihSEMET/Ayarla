using System.Text.Json;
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
    private static readonly TimeSpan ProviderTimeout = TimeSpan.FromSeconds(12);
    private readonly IBusinessAddressCatalog _addressCatalog;
    private readonly IBusinessLocationVerificationService _locationVerification;
    private readonly ILogger<LocationController> _logger;
    private readonly TimeProvider _timeProvider;

    public LocationController(
        IBusinessAddressCatalog addressCatalog,
        IBusinessLocationVerificationService locationVerification,
        ILogger<LocationController> logger,
        TimeProvider? timeProvider = null)
    {
        _addressCatalog = addressCatalog;
        _locationVerification = locationVerification;
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    [HttpGet("provinces")]
    public Task<IActionResult> GetProvinces(CancellationToken cancellationToken) =>
        ExecuteCatalogAsync(_addressCatalog.GetProvincesAsync, cancellationToken);

    [HttpGet("provinces/{provinceId:int}/districts")]
    public Task<IActionResult> GetDistricts(
        int provinceId,
        CancellationToken cancellationToken) =>
        ExecuteCatalogAsync(token => _addressCatalog.GetDistrictsAsync(
            provinceId,
            token), cancellationToken);

    [HttpGet("districts/{districtId:int}/neighborhoods")]
    public Task<IActionResult> GetNeighborhoods(
        int districtId,
        CancellationToken cancellationToken) =>
        ExecuteCatalogAsync(token => _addressCatalog.GetNeighborhoodsAsync(
            districtId,
            token), cancellationToken);

    [HttpPost("verify-business")]
    public Task<IActionResult> VerifyBusiness(
        [FromBody] VerifyBusinessLocationDto request,
        CancellationToken cancellationToken) =>
        ExecuteProviderAsync(
            token => _locationVerification.VerifyAsync(request, token),
            "Business location verification provider failed.",
            "Adres doğrulama servisine şu anda ulaşılamıyor. Lütfen tekrar dene.",
            cancellationToken);

    private Task<IActionResult> ExecuteCatalogAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken) =>
        ExecuteProviderAsync(
            operation,
            "Business address catalog provider failed.",
            "Adres listesi şu anda yüklenemiyor. Lütfen tekrar dene.",
            cancellationToken);

    private async Task<IActionResult> ExecuteProviderAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        string logMessage,
        string safeMessage,
        CancellationToken cancellationToken)
    {
        using var timeoutSource = new CancellationTokenSource(ProviderTimeout, _timeProvider);
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            timeoutSource.Token);
        try
        {
            // Bound the complete provider chain, including rate-limit waits and response bodies.
            return Ok(await operation(linkedSource.Token).WaitAsync(linkedSource.Token));
        }
        catch (Exception exception) when (
            exception is HttpRequestException or JsonException ||
            exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(exception, "{ProviderFailure}", logMessage);
            throw new ExternalDependencyException(safeMessage, exception);
        }
    }
}

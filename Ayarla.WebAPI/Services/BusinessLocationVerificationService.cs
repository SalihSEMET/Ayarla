using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Ayarla.Application.DTOs.BusinessLocation;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Models.BusinessLocation;
using Microsoft.AspNetCore.DataProtection;

namespace Ayarla.WebAPI.Services;

public sealed class BusinessLocationVerificationService : IBusinessLocationVerificationService
{
    private const string TurkeyTimeZoneId = "Europe/Istanbul";
    private readonly IBusinessAddressCatalog _addressCatalog;
    private readonly IAddressGeocoder _geocoder;
    private readonly IDataProtector _protector;
    private readonly TimeProvider _timeProvider;
    private readonly BusinessLocationVerificationOptions _options;

    public BusinessLocationVerificationService(
        IBusinessAddressCatalog addressCatalog,
        IAddressGeocoder geocoder,
        IDataProtectionProvider dataProtectionProvider,
        TimeProvider timeProvider,
        BusinessLocationVerificationOptions options,
        IDemoWorkspace? workspace = null)
    {
        _addressCatalog = addressCatalog;
        _geocoder = geocoder;
        _protector = dataProtectionProvider.CreateProtector(
            "Ayarla.BusinessLocationVerification.v1");
        if (workspace?.Enabled == true)
            _protector = _protector.CreateProtector((workspace.Id ?? throw new InvalidOperationException("Demo workspace required.")).ToString("N"));
        _timeProvider = timeProvider;
        _options = options;
    }

    public async Task<BusinessLocationVerificationDto> VerifyAsync(
        VerifyBusinessLocationDto request,
        CancellationToken cancellationToken = default)
    {
        ValidateDeviceLocation(request);
        if (request.ApplicationId == Guid.Empty || string.IsNullOrWhiteSpace(request.OwnerEmail))
            throw new RequestValidationException("İşletme başvurusu ve e-posta bilgisi gerekli.");
        var address = await _addressCatalog.ResolveAsync(
            request.ProvinceId,
            request.DistrictId,
            request.NeighborhoodId,
            cancellationToken);
        var geocoded = await _geocoder.GeocodeAsync(
            address,
            request.Street,
            request.AddressDetail,
            cancellationToken);
        ValidateCoordinate(geocoded.Latitude, geocoded.Longitude, "Harita adresi");

        var distanceMeters = CalculateDistanceMeters(
            request.DeviceLatitude,
            request.DeviceLongitude,
            geocoded.Latitude,
            geocoded.Longitude);
        var allowedDistance = _options.MaxDeviceDistanceMeters + request.DeviceAccuracyMeters;
        if (distanceMeters > allowedDistance)
        {
            throw new RequestValidationException(
                "Cihaz konumu seçilen işletme adresinden çok uzakta. " +
                "İşletme konumundayken tekrar dene veya adresi kontrol et.");
        }

        var expiresAtUtc = _timeProvider.GetUtcNow().UtcDateTime
            .AddMinutes(_options.TokenLifetimeMinutes);
        var payload = new LocationVerificationPayload
        {
            ApplicationId = request.ApplicationId,
            OwnerEmail = request.OwnerEmail.Trim().ToUpperInvariant(),
            Nonce = Guid.NewGuid(),
            ProvinceId = address.ProvinceId,
            ProvinceName = address.ProvinceName,
            DistrictId = address.DistrictId,
            DistrictName = address.DistrictName,
            NeighborhoodId = address.NeighborhoodId,
            NeighborhoodName = address.NeighborhoodName,
            Street = NormalizeAddressPart(request.Street),
            AddressDetail = NormalizeAddressPart(request.AddressDetail),
            Latitude = geocoded.Latitude,
            Longitude = geocoded.Longitude,
            TimeZoneId = TurkeyTimeZoneId,
            ExpiresAtUtc = expiresAtUtc
        };
        var token = _protector.Protect(JsonSerializer.Serialize(payload));

        return new BusinessLocationVerificationDto
        {
            VerificationToken = token,
            ExpiresAtUtc = expiresAtUtc,
            DisplayAddress = $"{request.Street.Trim()}, {address.NeighborhoodName}, " +
                $"{address.DistrictName}/{address.ProvinceName}",
            Attribution = geocoded.Attribution
        };
    }

    public VerifiedBusinessLocation ReadVerifiedLocation(
        string verificationToken,
        int provinceId,
        int districtId,
        int neighborhoodId,
        string street,
        string addressDetail)
    {
        LocationVerificationPayload payload;
        try
        {
            var json = _protector.Unprotect(verificationToken);
            payload = JsonSerializer.Deserialize<LocationVerificationPayload>(json)
                ?? throw new CryptographicException("Location payload is empty.");
        }
        catch (Exception exception) when (
            exception is CryptographicException or JsonException or ArgumentException)
        {
            throw new RequestValidationException(
                "Konum doğrulaması geçersiz. Adresi yeniden doğrula.");
        }

        if (payload.ExpiresAtUtc <= _timeProvider.GetUtcNow().UtcDateTime)
        {
            throw new RequestValidationException(
                "Konum doğrulamasının süresi doldu. Adresi yeniden doğrula.");
        }

        if (payload.ProvinceId != provinceId ||
            payload.DistrictId != districtId ||
            payload.NeighborhoodId != neighborhoodId ||
            !string.Equals(payload.Street, NormalizeAddressPart(street), StringComparison.Ordinal) ||
            !string.Equals(
                payload.AddressDetail,
                NormalizeAddressPart(addressDetail),
                StringComparison.Ordinal))
        {
            throw new RequestValidationException(
                "Adres doğrulamadan sonra değiştirildi. Konumu yeniden doğrula.");
        }

        ValidateCoordinate(payload.Latitude, payload.Longitude, "Doğrulanmış adres");
        return new VerifiedBusinessLocation(
            payload.ProvinceName,
            payload.DistrictName,
            payload.NeighborhoodName,
            payload.Latitude,
            payload.Longitude,
            payload.TimeZoneId);
    }

    public VerifiedBusinessLocation ReadApplicationBoundLocation(string token, Guid applicationId, string ownerEmail,
        int provinceId, int districtId, int neighborhoodId, string street, string addressDetail)
    {
        var location = ReadVerifiedLocation(token, provinceId, districtId, neighborhoodId, street, addressDetail);
        var payload = JsonSerializer.Deserialize<LocationVerificationPayload>(_protector.Unprotect(token))!;
        if (applicationId == Guid.Empty || payload.Nonce == Guid.Empty || payload.ApplicationId != applicationId ||
            !string.Equals(payload.OwnerEmail, ownerEmail.Trim().ToUpperInvariant(), StringComparison.Ordinal))
            throw new RequestValidationException("Konum doğrulaması bu işletme başvurusuna ait değil. Yeniden doğrula.");
        return location with { ApplicationId = applicationId, Nonce = payload.Nonce };
    }

    private void ValidateDeviceLocation(VerifyBusinessLocationDto request)
    {
        ValidateCoordinate(request.DeviceLatitude, request.DeviceLongitude, "Cihaz konumu");
        if (!double.IsFinite(request.DeviceAccuracyMeters) ||
            request.DeviceAccuracyMeters < 0 ||
            request.DeviceAccuracyMeters > _options.MaxDeviceAccuracyMeters)
        {
            throw new RequestValidationException(
                "Cihaz konumu yeterince hassas değil. Konum servislerini açıp tekrar dene.");
        }

        if (request.DeviceLatitude is < 35.5 or > 42.5 ||
            request.DeviceLongitude is < 25.5 or > 45.0)
        {
            throw new RequestValidationException(
                "İşletme kaydı için cihaz konumu Türkiye sınırları içinde olmalıdır.");
        }
    }

    private static void ValidateCoordinate(double latitude, double longitude, string label)
    {
        if (!double.IsFinite(latitude) || latitude is < -90 or > 90 ||
            !double.IsFinite(longitude) || longitude is < -180 or > 180)
        {
            throw new RequestValidationException($"{label} geçerli değil.");
        }
    }

    private static string NormalizeAddressPart(string value) =>
        string.Join(' ', value.Trim().Split(
                (char[]?)null,
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .ToUpper(new CultureInfo("tr-TR"));

    private static double CalculateDistanceMeters(
        double firstLatitude,
        double firstLongitude,
        double secondLatitude,
        double secondLongitude)
    {
        const double earthRadiusMeters = 6_371_000;
        static double ToRadians(double degrees) => degrees * Math.PI / 180;

        var latitudeDelta = ToRadians(secondLatitude - firstLatitude);
        var longitudeDelta = ToRadians(secondLongitude - firstLongitude);
        var firstLatitudeRadians = ToRadians(firstLatitude);
        var secondLatitudeRadians = ToRadians(secondLatitude);
        var haversine = Math.Pow(Math.Sin(latitudeDelta / 2), 2) +
            Math.Cos(firstLatitudeRadians) * Math.Cos(secondLatitudeRadians) *
            Math.Pow(Math.Sin(longitudeDelta / 2), 2);
        return earthRadiusMeters * 2 * Math.Atan2(
            Math.Sqrt(haversine),
            Math.Sqrt(1 - haversine));
    }

    private sealed class LocationVerificationPayload
    {
        public Guid ApplicationId { get; init; }
        public Guid Nonce { get; init; }
        public string OwnerEmail { get; init; } = string.Empty;
        public int ProvinceId { get; init; }
        public string ProvinceName { get; init; } = string.Empty;
        public int DistrictId { get; init; }
        public string DistrictName { get; init; } = string.Empty;
        public int NeighborhoodId { get; init; }
        public string NeighborhoodName { get; init; } = string.Empty;
        public string Street { get; init; } = string.Empty;
        public string AddressDetail { get; init; } = string.Empty;
        public double Latitude { get; init; }
        public double Longitude { get; init; }
        public string TimeZoneId { get; init; } = string.Empty;
        public DateTime ExpiresAtUtc { get; init; }
    }
}

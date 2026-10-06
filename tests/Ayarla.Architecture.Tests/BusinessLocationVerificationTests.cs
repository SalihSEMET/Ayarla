using Ayarla.Application.DTOs.BusinessLocation;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces.Services;
using Ayarla.Application.Models.BusinessLocation;
using Ayarla.WebAPI.Services;
using Microsoft.AspNetCore.DataProtection;

namespace Ayarla.Architecture.Tests;

public sealed class BusinessLocationVerificationTests
{
    private static readonly DateTimeOffset Now =
        new(2030, 1, 2, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("https://nominatim.openstreetmap.org/")]
    [InlineData("https://maps.example.test/nominatim/")]
    public void Geocoder_endpoint_is_configurable_without_changing_search_protocol(string baseUrl)
    {
        var options = new BusinessLocationVerificationOptions { GeocoderBaseUrl = baseUrl };

        Assert.Equal(baseUrl, options.GetGeocoderBaseUri().AbsoluteUri);
    }

    [Theory]
    [InlineData("")]
    [InlineData("relative/path/")]
    [InlineData("http://maps.example.test/")]
    [InlineData("https://user:password@maps.example.test/")]
    [InlineData("https://maps.example.test/?key=value")]
    [InlineData("https://maps.example.test/#fragment")]
    [InlineData("https://maps.example.test/nominatim")]
    public void Geocoder_endpoint_rejects_unsafe_or_ambiguous_base_urls(string baseUrl)
    {
        var options = new BusinessLocationVerificationOptions { GeocoderBaseUrl = baseUrl };

        Assert.Throws<InvalidOperationException>(() => options.GetGeocoderBaseUri());
    }

    [Fact]
    public async Task Verification_binds_canonical_address_and_server_coordinates()
    {
        var timeProvider = new MutableTimeProvider(Now);
        var service = CreateService(timeProvider, 40.879, 29.07);
        var request = CreateRequest(40.88, 29.071);

        var verification = await service.VerifyAsync(request);
        var location = service.ReadVerifiedLocation(
            verification.VerificationToken,
            request.ProvinceId,
            request.DistrictId,
            request.NeighborhoodId,
            request.Street,
            request.AddressDetail);

        Assert.Equal("İstanbul", location.City);
        Assert.Equal("Adalar", location.District);
        Assert.Equal("Burgazada", location.Neighborhood);
        Assert.Equal(40.879, location.Latitude);
        Assert.Equal(29.07, location.Longitude);
        Assert.Equal("Europe/Istanbul", location.TimeZoneId);
        Assert.DoesNotContain("40.879", verification.DisplayAddress);
        Assert.Equal("© OpenStreetMap katkıda bulunanlar", verification.Attribution);
    }

    [Fact]
    public async Task Verification_token_is_bound_to_application_and_owner_and_contains_a_nonce()
    {
        var service = CreateService(new MutableTimeProvider(Now), 40.879, 29.07);
        var request = CreateRequest(40.88, 29.071);
        var proof = await service.VerifyAsync(request);
        var location = service.ReadApplicationBoundLocation(proof.VerificationToken, request.ApplicationId, request.OwnerEmail,
            request.ProvinceId, request.DistrictId, request.NeighborhoodId, request.Street, request.AddressDetail);
        Assert.Equal(request.ApplicationId, location.ApplicationId);
        Assert.NotEqual(Guid.Empty, location.Nonce);
        Assert.Throws<RequestValidationException>(() => service.ReadApplicationBoundLocation(proof.VerificationToken, Guid.NewGuid(), request.OwnerEmail,
            request.ProvinceId, request.DistrictId, request.NeighborhoodId, request.Street, request.AddressDetail));
        Assert.Throws<RequestValidationException>(() => service.ReadApplicationBoundLocation(proof.VerificationToken, request.ApplicationId, "other@example.test",
            request.ProvinceId, request.DistrictId, request.NeighborhoodId, request.Street, request.AddressDetail));
    }

    [Fact]
    public async Task Verification_token_rejects_address_changes_and_expiry()
    {
        var timeProvider = new MutableTimeProvider(Now);
        var service = CreateService(timeProvider, 40.879, 29.07);
        var request = CreateRequest(40.88, 29.071);
        var verification = await service.VerifyAsync(request);

        Assert.Throws<RequestValidationException>(() => service.ReadVerifiedLocation(
            verification.VerificationToken,
            request.ProvinceId,
            request.DistrictId,
            request.NeighborhoodId,
            "Başka Sokak",
            request.AddressDetail));

        timeProvider.Advance(TimeSpan.FromMinutes(11));
        Assert.Throws<RequestValidationException>(() => service.ReadVerifiedLocation(
            verification.VerificationToken,
            request.ProvinceId,
            request.DistrictId,
            request.NeighborhoodId,
            request.Street,
            request.AddressDetail));
    }

    [Fact]
    public async Task Verification_rejects_device_far_from_geocoded_address()
    {
        var service = CreateService(new MutableTimeProvider(Now), 40.879, 29.07);

        var exception = await Assert.ThrowsAsync<RequestValidationException>(() =>
            service.VerifyAsync(CreateRequest(39.92, 32.85)));

        Assert.Contains("çok uzakta", exception.Message);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3001)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public async Task Verification_preserves_device_accuracy_limit(double accuracyMeters)
    {
        var service = CreateService(new MutableTimeProvider(Now), 40.879, 29.07);

        var exception = await Assert.ThrowsAsync<RequestValidationException>(() =>
            service.VerifyAsync(CreateRequest(40.88, 29.071, accuracyMeters)));

        Assert.Contains("yeterince hassas değil", exception.Message);
    }

    [Theory]
    [InlineData(43, 29)]
    [InlineData(35, 29)]
    [InlineData(41, 25)]
    [InlineData(41, 46)]
    public async Task Verification_preserves_Turkey_device_bounds(
        double latitude,
        double longitude)
    {
        var service = CreateService(new MutableTimeProvider(Now), 40.879, 29.07);

        var exception = await Assert.ThrowsAsync<RequestValidationException>(() =>
            service.VerifyAsync(CreateRequest(latitude, longitude)));

        Assert.Contains("Türkiye sınırları", exception.Message);
    }

    [Theory]
    [InlineData(double.NaN, 29)]
    [InlineData(41, double.PositiveInfinity)]
    [InlineData(91, 29)]
    [InlineData(41, 181)]
    public async Task Verification_rejects_invalid_provider_coordinates(
        double latitude,
        double longitude)
    {
        var service = CreateService(new MutableTimeProvider(Now), latitude, longitude);

        var exception = await Assert.ThrowsAsync<RequestValidationException>(() =>
            service.VerifyAsync(CreateRequest(40.88, 29.071)));

        Assert.Contains("Harita adresi geçerli değil", exception.Message);
    }

    [Fact]
    public async Task Verification_does_not_replace_a_missing_map_address_with_device_coordinates()
    {
        var service = new BusinessLocationVerificationService(
            new StubAddressCatalog(),
            new MissingAddressGeocoder(),
            new EphemeralDataProtectionProvider(),
            new MutableTimeProvider(Now),
            new BusinessLocationVerificationOptions());

        var exception = await Assert.ThrowsAsync<RequestValidationException>(() =>
            service.VerifyAsync(CreateRequest(40.88, 29.071)));

        Assert.Equal("Map address missing", exception.Message);
    }

    [Theory]
    [InlineData("province")]
    [InlineData("district")]
    [InlineData("neighborhood")]
    [InlineData("detail")]
    public async Task Verification_token_preserves_all_address_bindings(string changedPart)
    {
        var service = CreateService(new MutableTimeProvider(Now), 40.879, 29.07);
        var request = CreateRequest(40.88, 29.071);
        var verification = await service.VerifyAsync(request);

        var exception = Assert.Throws<RequestValidationException>(() => service.ReadVerifiedLocation(
            verification.VerificationToken,
            changedPart == "province" ? request.ProvinceId + 1 : request.ProvinceId,
            changedPart == "district" ? request.DistrictId + 1 : request.DistrictId,
            changedPart == "neighborhood" ? request.NeighborhoodId + 1 : request.NeighborhoodId,
            request.Street,
            changedPart == "detail" ? "No 99" : request.AddressDetail));

        Assert.Contains("doğrulamadan sonra değiştirildi", exception.Message);
    }

    private static BusinessLocationVerificationService CreateService(
        TimeProvider timeProvider,
        double geocodedLatitude,
        double geocodedLongitude) =>
        new(
            new StubAddressCatalog(),
            new StubGeocoder(geocodedLatitude, geocodedLongitude),
            new EphemeralDataProtectionProvider(),
            timeProvider,
            new BusinessLocationVerificationOptions
            {
                TokenLifetimeMinutes = 10,
                MaxDeviceAccuracyMeters = 3000,
                MaxDeviceDistanceMeters = 5000
            });

    private static VerifyBusinessLocationDto CreateRequest(
        double deviceLatitude,
        double deviceLongitude,
        double accuracyMeters = 25) => new()
    {
        ProvinceId = 34,
        ApplicationId = Guid.Parse("55a8a4b1-61e5-46f3-9f6e-b7f24e6a8e40"),
        OwnerEmail = "owner@example.test",
        DistrictId = 1103,
        NeighborhoodId = 40139,
        Street = "Kalpazankaya Sokak",
        AddressDetail = "No 1",
        DeviceLatitude = deviceLatitude,
        DeviceLongitude = deviceLongitude,
        DeviceAccuracyMeters = accuracyMeters
    };

    private sealed class StubAddressCatalog : IBusinessAddressCatalog
    {
        public Task<IReadOnlyList<AddressOptionDto>> GetProvincesAsync(
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<AddressOptionDto>> GetDistrictsAsync(
            int provinceId,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<AddressOptionDto>> GetNeighborhoodsAsync(
            int districtId,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<CanonicalBusinessAddress> ResolveAsync(
            int provinceId,
            int districtId,
            int neighborhoodId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new CanonicalBusinessAddress(
                34,
                "İstanbul",
                1103,
                "Adalar",
                40139,
                "Burgazada"));
    }

    private sealed class StubGeocoder : IAddressGeocoder
    {
        private readonly double _latitude;
        private readonly double _longitude;

        public StubGeocoder(double latitude, double longitude)
        {
            _latitude = latitude;
            _longitude = longitude;
        }

        public Task<GeocodedAddressPoint> GeocodeAsync(
            CanonicalBusinessAddress address,
            string street,
            string addressDetail,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new GeocodedAddressPoint(
                _latitude,
                _longitude,
                "Test address",
                "© OpenStreetMap katkıda bulunanlar"));
    }

    private sealed class MissingAddressGeocoder : IAddressGeocoder
    {
        public Task<GeocodedAddressPoint> GeocodeAsync(
            CanonicalBusinessAddress address,
            string street,
            string addressDetail,
            CancellationToken cancellationToken = default) =>
            Task.FromException<GeocodedAddressPoint>(
                new RequestValidationException("Map address missing"));
    }

    private sealed class MutableTimeProvider : TimeProvider
    {
        private DateTimeOffset _now;

        public MutableTimeProvider(DateTimeOffset now)
        {
            _now = now;
        }

        public void Advance(TimeSpan duration) => _now += duration;
        public override DateTimeOffset GetUtcNow() => _now;
    }
}

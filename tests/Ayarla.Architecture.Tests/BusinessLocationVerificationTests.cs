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
        double deviceLongitude) => new()
    {
        ProvinceId = 34,
        DistrictId = 1103,
        NeighborhoodId = 40139,
        Street = "Kalpazankaya Sokak",
        AddressDetail = "No 1",
        DeviceLatitude = deviceLatitude,
        DeviceLongitude = deviceLongitude,
        DeviceAccuracyMeters = 25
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

namespace Ayarla.Application.Models.BusinessLocation;

public sealed record VerifiedBusinessLocation(
    string City,
    string District,
    string Neighborhood,
    double Latitude,
    double Longitude,
    string TimeZoneId,
    Guid ApplicationId = default,
    Guid Nonce = default);

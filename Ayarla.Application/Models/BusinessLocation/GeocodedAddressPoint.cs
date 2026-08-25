namespace Ayarla.Application.Models.BusinessLocation;

public sealed record GeocodedAddressPoint(
    double Latitude,
    double Longitude,
    string DisplayName,
    string Attribution);

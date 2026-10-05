namespace Ayarla.WebAPI.Services;

public sealed class BusinessLocationVerificationOptions
{
    public const string SectionName = "BusinessLocationVerification";

    public string GeocoderBaseUrl { get; init; } = "https://nominatim.openstreetmap.org/";
    public int TokenLifetimeMinutes { get; init; } = 10;
    public double MaxDeviceAccuracyMeters { get; init; } = 3000;
    public double MaxDeviceDistanceMeters { get; init; } = 5000;

    public Uri GetGeocoderBaseUri()
    {
        if (!Uri.TryCreate(GeocoderBaseUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) ||
            !uri.AbsolutePath.EndsWith('/'))
        {
            throw new InvalidOperationException(
                "BusinessLocationVerification:GeocoderBaseUrl must be an HTTPS base URL " +
                "ending in '/', without credentials, query or fragment.");
        }

        return uri;
    }
}

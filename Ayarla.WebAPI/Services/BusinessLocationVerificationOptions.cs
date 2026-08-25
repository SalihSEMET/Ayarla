namespace Ayarla.WebAPI.Services;

public sealed class BusinessLocationVerificationOptions
{
    public const string SectionName = "BusinessLocationVerification";

    public int TokenLifetimeMinutes { get; init; } = 10;
    public double MaxDeviceAccuracyMeters { get; init; } = 3000;
    public double MaxDeviceDistanceMeters { get; init; } = 5000;
}

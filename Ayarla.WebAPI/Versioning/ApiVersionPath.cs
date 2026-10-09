using Microsoft.AspNetCore.Http;

namespace Ayarla.WebAPI.Versioning;

public enum ApiPathKind { NonApi, Legacy, V1, UnsupportedVersion }

public static class ApiVersionPath
{
    // Reserve explicit version segments, including a future attribute route v{version}.
    public static bool IsVersionSegment(string segment) => segment.Length > 1 &&
        (segment[0] is 'v' or 'V') && (char.IsAsciiDigit(segment[1]) || segment[1] == '{');

    public static ApiPathKind Classify(PathString path)
    {
        if (!path.StartsWithSegments("/api", out var remainder)) return ApiPathKind.NonApi;
        var segment = (remainder.Value ?? "").TrimStart('/').Split('/', 2)[0];
        if (segment.Equals("v1", StringComparison.OrdinalIgnoreCase)) return ApiPathKind.V1;
        return IsVersionSegment(segment) ? ApiPathKind.UnsupportedVersion : ApiPathKind.Legacy;
    }
}

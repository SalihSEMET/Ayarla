using System.Net.Sockets;

namespace Ayarla.WebAPI.Hosting;

/// <summary>
/// Opt-in, restricted cloud bootstrap host. It never creates the normal API,
/// database contexts, workers, authentication or forwarded-header middleware.
/// Replace this revision with the real API after verifying its gateway peers.
/// </summary>
public static class PortfolioIngressProbe
{
    public static async Task<bool> TryRunAsync(string[] args)
    {
        if (Environment.GetEnvironmentVariable("AYARLA_INGRESS_PROBE") != "true") return false;
        var builder = WebApplication.CreateBuilder(args);
        var allowedHost = builder.Configuration["AllowedHosts"] ?? "";
        if (!OperatingSystem.IsLinux() || !builder.Environment.IsProduction() ||
            !allowedHost.EndsWith(".swedencentral.azurecontainerapps.io", StringComparison.Ordinal) ||
            Uri.CheckHostName(allowedHost) != UriHostNameType.Dns ||
            !string.IsNullOrEmpty(builder.Configuration.GetConnectionString("DefaultConnection")))
            throw new InvalidOperationException("Ingress probe requires a credential-free Linux Production cloud host.");

        builder.Logging.ClearProviders();
        var app = builder.Build();
        app.Use(async (http, next) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            http.Response.Headers["X-Content-Type-Options"] = "nosniff";
            await next(http);
        });
        app.MapGet("/health/live", () => new { status = "healthy", mode = "ingress-probe" });
        app.MapGet("/health/ingress", (HttpContext http) =>
        {
            var peer = http.Connection.RemoteIpAddress;
            if (peer?.IsIPv4MappedToIPv6 == true) peer = peer.MapToIPv4();
            // Only the direct socket peer is returned, never client-supplied
            // X-Forwarded-For, cookies, configuration, SQL credentials or tokens.
            return Results.Json(new
            {
                mode = "ingress-probe",
                peer = peer?.ToString(),
                family = peer?.AddressFamily == AddressFamily.InterNetwork ? "ipv4" : "ipv6",
                forwardedProtocol = http.Request.Headers["X-Forwarded-Proto"].ToString() == "https" ? "https" : "unexpected",
                keyRingMounted = Directory.Exists(PortfolioHostingOptions.KeyRingPath) &&
                    File.ReadLines("/proc/self/mountinfo").Any(line =>
                        line.Split(' ', StringSplitOptions.RemoveEmptyEntries).ElementAtOrDefault(4) == PortfolioHostingOptions.KeyRingPath)
            });
        });
        app.MapFallback(() => Results.StatusCode(StatusCodes.Status503ServiceUnavailable));
        await app.RunAsync();
        return true;
    }
}

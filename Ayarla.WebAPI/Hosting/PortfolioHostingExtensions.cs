using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Ayarla.WebAPI.Hosting;

public static class PortfolioHostingExtensions
{
    public static void AddPortfolioHosting(this IServiceCollection services, PortfolioHostingOptions settings)
    {
        if (!settings.Enabled) return;
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1; // ACA supplies the rightmost client IP; never trust the whole chain.
            options.KnownProxies.Clear();
            options.KnownIPNetworks.Clear();
            foreach (var cidr in settings.TrustedProxyNetworks)
            {
                var network = System.Net.IPNetwork.Parse(cidr);
                options.KnownIPNetworks.Add(network);
                // Dual-mode Kestrel sockets can represent the same IPv4 hop as IPv6.
                if (network.BaseAddress.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                    options.KnownIPNetworks.Add(new System.Net.IPNetwork(network.BaseAddress.MapToIPv6(), network.PrefixLength + 96));
            }
        });
        services.AddHttpsRedirection(options => options.HttpsPort = 443);
        services.AddHsts(options => { options.MaxAge = TimeSpan.FromDays(30); options.IncludeSubDomains = false; });
        services.AddHealthChecks().AddCheck<PortfolioSqlHealthCheck>("portfolio-sql", tags: ["ready"]);

        // Reject an ephemeral folder that happens to have the same path. Azure Files
        // must be mounted at this exact directory by the deployment configuration.
        if (!Directory.Exists(PortfolioHostingOptions.KeyRingPath) ||
            !File.ReadLines("/proc/self/mountinfo").Any(line =>
                line.Split(' ', StringSplitOptions.RemoveEmptyEntries).ElementAtOrDefault(4) == PortfolioHostingOptions.KeyRingPath))
            throw new InvalidOperationException("Mount persistent storage at the configured Data Protection key directory.");

        X509Certificate2 certificate;
        byte[] bytes;
        try { bytes = Convert.FromBase64String(settings.CertificateBase64); }
        catch (FormatException) { throw new InvalidOperationException("Invalid Data Protection certificate configuration."); }
        try
        {
            certificate = X509CertificateLoader.LoadPkcs12(bytes, settings.CertificatePassword, X509KeyStorageFlags.EphemeralKeySet);
        }
        catch (CryptographicException) { throw new InvalidOperationException("Unable to load Data Protection certificate from hosting secrets."); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
        using var privateKey = certificate.GetRSAPrivateKey();
        if (!certificate.HasPrivateKey || privateKey is null || privateKey.KeySize < 2048 ||
            certificate.NotBefore.ToUniversalTime() > DateTime.UtcNow || certificate.NotAfter.ToUniversalTime() <= DateTime.UtcNow)
        {
            certificate.Dispose();
            throw new InvalidOperationException("Data Protection requires a valid RSA private certificate of at least 2048 bits.");
        }
        services.AddDataProtection().SetApplicationName("Ayarla.Portfolio")
            .PersistKeysToFileSystem(new DirectoryInfo(PortfolioHostingOptions.KeyRingPath))
            .ProtectKeysWithCertificate(certificate);
    }

    public static void UsePortfolioHosting(this WebApplication app, PortfolioHostingOptions settings)
    {
        if (!settings.Enabled) return;
        app.UseForwardedHeaders(); // Before redirects, authentication and IP rate limits.
        var live = new HealthCheckOptions { Predicate = _ => false, ResponseWriter = WriteHealthAsync };
        var ready = new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready"), ResponseWriter = WriteHealthAsync };
        // Probes use the private container HTTP port and must not be redirected.
        // These endpoints expose only a coarse status, never errors/configuration.
        app.UseHealthChecks("/health/live", live);
        app.UseHealthChecks("/health/ready", ready);
        app.UseHsts();
        app.Use(async (http, next) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            http.Response.Headers["X-Content-Type-Options"] = "nosniff";
            http.Response.Headers["Referrer-Policy"] = "no-referrer";
            await next(http);
        });
    }

    private static Task WriteHealthAsync(HttpContext http, HealthReport report)
    {
        http.Response.Headers.CacheControl = "no-store";
        return http.Response.WriteAsJsonAsync(new { status = report.Status == HealthStatus.Healthy ? "healthy" : "unavailable" }, http.RequestAborted);
    }
}

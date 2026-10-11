using System.Net;
using Microsoft.Data.SqlClient;

namespace Ayarla.WebAPI.Hosting;

// Opt-in only. These settings do not change the local Development installation.
public sealed class PortfolioHostingOptions
{
    public const string SectionName = "PortfolioHosting";
    public bool Enabled { get; set; }
    public string ClientOrigin { get; set; } = "";
    public string[] TrustedProxyNetworks { get; set; } = [];
    public string CertificateBase64 { get; set; } = "";
    public string CertificatePassword { get; set; } = "";
    public const string KeyRingPath = "/var/ayarla/keys";

    public void Validate(IHostEnvironment environment, bool demoEnabled, string connection, string? allowedHosts)
    {
        if (!Enabled) return;
        if (!environment.IsProduction() || !demoEnabled || !OperatingSystem.IsLinux())
            throw new InvalidOperationException("Portfolio hosting requires Production, isolated demo mode and Linux.");
        if (string.Equals(Environment.GetEnvironmentVariable("ASPNETCORE_FORWARDEDHEADERS_ENABLED"), "true", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Use the explicit trusted proxy list, not automatic forwarded-header trust.");
        if (!TryHttpsOrigin(ClientOrigin, out _) || string.IsNullOrWhiteSpace(allowedHosts) ||
            allowedHosts.Split(';').Any(host => string.IsNullOrWhiteSpace(host) || host.Contains('*') || host.Contains('/') || host.Contains(':')))
            throw new InvalidOperationException("Portfolio hosting requires an exact HTTPS client origin and explicit API AllowedHosts.");
        if (TrustedProxyNetworks.Length is < 1 or > 8)
            throw new InvalidOperationException("Configure 1-8 verified ingress proxy CIDRs before hosting.");
        foreach (var cidr in TrustedProxyNetworks)
        {
            if (!IPNetwork.TryParse(cidr, out var network) ||
                network.PrefixLength < (network.BaseAddress.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? 16 : 48))
                throw new InvalidOperationException("Proxy CIDRs must be valid and narrowly scoped; trust-all ranges are forbidden.");
        }
        var sql = new SqlConnectionStringBuilder(connection);
        var host = sql.DataSource.Replace("tcp:", "", StringComparison.OrdinalIgnoreCase).Split(',')[0];
        if (!host.EndsWith(".database.windows.net", StringComparison.OrdinalIgnoreCase) ||
            sql.TrustServerCertificate || sql.Encrypt == SqlConnectionEncryptOption.Optional ||
            sql.IntegratedSecurity || sql.MaxPoolSize > 20)
            throw new InvalidOperationException("Portfolio hosting requires encrypted Azure SQL, certificate validation and a pool capped at 20.");
        if (string.IsNullOrWhiteSpace(CertificateBase64) || string.IsNullOrWhiteSpace(CertificatePassword))
            throw new InvalidOperationException("Portfolio hosting requires a private Data Protection certificate in hosting secrets.");
    }

    public static bool TryHttpsOrigin(string? value, out Uri? origin)
    {
        origin = null;
        return Uri.TryCreate(value, UriKind.Absolute, out origin) && origin.Scheme == Uri.UriSchemeHttps &&
               !origin.IsLoopback && Uri.CheckHostName(origin.Host) == UriHostNameType.Dns &&
               origin.AbsolutePath == "/" && origin.IsDefaultPort && origin.UserInfo == "" &&
               origin.Query == "" && origin.Fragment == "" && value == origin.GetLeftPart(UriPartial.Authority);
    }
}

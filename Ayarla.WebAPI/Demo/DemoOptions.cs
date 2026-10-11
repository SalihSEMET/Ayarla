using Microsoft.Data.SqlClient;

namespace Ayarla.WebAPI.Demo;

public sealed class DemoOptions
{
    public const string SectionName = "PortfolioDemo";
    public bool Enabled { get; set; }
    public void Validate(string connection)
    {
        if (!Enabled) return;
        var builder = new SqlConnectionStringBuilder(connection);
        if (!builder.InitialCatalog.EndsWith("Portfolio", StringComparison.OrdinalIgnoreCase) ||
            builder.InitialCatalog.Equals("Ayarla", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Isolated demo requires a separate *Portfolio database, never the local Ayarla baseline.");
    }
}

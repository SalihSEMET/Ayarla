namespace Ayarla.Infrastructure.Tests;

public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(
                Environment.GetEnvironmentVariable("AYARLA_TEST_SQLSERVER")))
        {
            Skip = "Set AYARLA_TEST_SQLSERVER to run the SQL Server integration test.";
        }
    }
}

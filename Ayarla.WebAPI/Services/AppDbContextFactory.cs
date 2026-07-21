using Ayarla.Application.Interfaces;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Ayarla.WebAPI.Services;

public class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<AppDbContext>();
        
        var connectionString = "Server=localhost\\SQLEXPRESS;Database=AyarlaDb;Trusted_Connection=True;TrustServerCertificate=True;";
        
        builder.UseSqlServer(connectionString);

        return new AppDbContext(builder.Options, new DesignTimeTenantService());
    }
}
public class DesignTimeTenantService : ITenantService
{
    public string? GetTenantSchema() => null;
    public Guid? GetTenantId() => null;
}
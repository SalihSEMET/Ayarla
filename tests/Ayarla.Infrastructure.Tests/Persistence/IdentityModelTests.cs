using Ayarla.Application.Interfaces;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Tests.Persistence;

public class IdentityModelTests
{
    [Fact]
    public void User_identity_has_no_legacy_single_role_or_tenant_fields()
    {
        Assert.Null(typeof(AppUser).GetProperty("Role"));
        Assert.Null(typeof(AppUser).GetProperty("TenantId"));
    }

    [Fact]
    public void Global_and_tenant_roles_have_separate_unique_indexes()
    {
        using var context = CreateContext();
        var entityType = context.Model.FindEntityType(typeof(UserRoleAssignment));

        Assert.NotNull(entityType);

        var indexes = entityType.GetIndexes().ToList();
        var tenantIndex = Assert.Single(indexes, index =>
            index.Properties.Select(property => property.Name)
                .SequenceEqual(["UserId", "TenantId", "Role"]));
        var globalIndex = Assert.Single(indexes, index =>
            index.Properties.Select(property => property.Name)
                .SequenceEqual(["UserId", "Role"]));

        Assert.True(tenantIndex.IsUnique);
        Assert.Equal("[TenantId] IS NOT NULL", tenantIndex.GetFilter());
        Assert.True(globalIndex.IsUnique);
        Assert.Equal("[TenantId] IS NULL", globalIndex.GetFilter());
    }

    [Fact]
    public void Refresh_sessions_use_database_managed_concurrency_tokens()
    {
        using var context = CreateContext();
        var entityType = context.Model.FindEntityType(typeof(AuthSession));
        var rowVersion = entityType?.FindProperty(nameof(AuthSession.RowVersion));

        Assert.NotNull(rowVersion);
        Assert.True(rowVersion.IsConcurrencyToken);
        Assert.Equal(Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.OnAddOrUpdate, rowVersion.ValueGenerated);
    }

    [Fact]
    public void Tenant_schema_name_uses_the_complete_identifier()
    {
        var first = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        var second = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaab");

        Assert.Equal($"tenant_{first:N}", TenantSchemaName.FromTenantId(first));
        Assert.NotEqual(
            TenantSchemaName.FromTenantId(first),
            TenantSchemaName.FromTenantId(second));
    }

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=localhost;Database=AyarlaTests;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;

        return new AppDbContext(options, new NoTenantService());
    }

    private sealed class NoTenantService : ITenantService
    {
        public Guid? GetTenantId() => null;
    }
}

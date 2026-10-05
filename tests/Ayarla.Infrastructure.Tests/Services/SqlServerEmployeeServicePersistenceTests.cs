using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Ayarla.Application.DTOs.EmployeeService;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.Infrastructure.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Ayarla.Infrastructure.Tests.Services;

public sealed class SqlServerEmployeeServicePersistenceTests
{
    private const string DatabasePrefix = "Ayarla_ServiceValidation_";

    [SqlServerFact]
    public async Task Validated_owner_service_creation_persists_under_Turkish_culture()
    {
        using var culture = new TurkishCultureScope();
        var connectionString = CreateIsolatedConnectionString();
        try
        {
            var scenario = await InitializeAsync(connectionString);
            await using var context = CreateContext(connectionString, scenario.TenantId);
            var manager = new EmployeeServiceManager(context, TimeProvider.System);
            foreach (var price in new[] { 1000m, 1000.25m })
            {
                var request = new CreateEmployeeServiceDto
                {
                    EmployeeId = scenario.EmployeeId,
                    ServiceName = "Test service",
                    DurationInMinutes = 30,
                    BufferInMinutes = 15,
                    Price = price
                };
                Validate(request);
                var id = await manager.AddServiceAsync(request);
                await AssertPersistedAsync(connectionString, scenario, id, price);
            }

            await using var otherTenantContext = CreateContext(
                connectionString, Guid.CreateVersion7());
            await Assert.ThrowsAsync<ResourceNotFoundException>(() =>
                new EmployeeServiceManager(otherTenantContext, TimeProvider.System)
                    .AddServiceAsync(new CreateEmployeeServiceDto
                    {
                        EmployeeId = scenario.EmployeeId,
                        ServiceName = "Cross-tenant service",
                        DurationInMinutes = 30,
                        BufferInMinutes = 15,
                        Price = 1000m
                    }));
        }
        finally
        {
            await DeleteIsolatedDatabaseAsync(connectionString);
        }
    }

    [SqlServerFact]
    public async Task Validated_employee_proposal_approval_persists_under_Turkish_culture()
    {
        using var culture = new TurkishCultureScope();
        var connectionString = CreateIsolatedConnectionString();
        try
        {
            var scenario = await InitializeAsync(connectionString);
            await using var context = CreateContext(connectionString, scenario.TenantId);
            var manager = new EmployeeServiceManager(context, TimeProvider.System);
            var proposal = new ProposeEmployeeServiceDto
            {
                ServiceName = "Proposed test service",
                ProposedDurationInMinutes = 30,
                ProposedBufferInMinutes = 15
            };
            Validate(proposal);
            var id = await manager.ProposeServiceAsync(scenario.UserId, proposal);

            await using (var pendingContext = CreateContext(connectionString, scenario.TenantId))
            {
                var pending = await pendingContext.EmployeeServices.AsNoTracking().SingleAsync();
                Assert.Equal(ServiceApprovalStatus.Pending, pending.ApprovalStatus);
                Assert.Null(pending.Price);
                Assert.Null(pending.DurationInMinutes);
            }

            var approval = new ApproveEmployeeServiceDto
            {
                DurationInMinutes = 30,
                BufferInMinutes = 15,
                Price = 1000m
            };
            Validate(approval);

            await using (var otherTenantContext = CreateContext(
                             connectionString, Guid.CreateVersion7()))
            {
                await Assert.ThrowsAsync<ResourceNotFoundException>(() =>
                    new EmployeeServiceManager(otherTenantContext, TimeProvider.System)
                        .ApproveServiceAsync(id, approval));
            }

            await manager.ApproveServiceAsync(id, approval);
            await AssertPersistedAsync(connectionString, scenario, id, approval.Price);
        }
        finally
        {
            await DeleteIsolatedDatabaseAsync(connectionString);
        }
    }

    private static void Validate(object request) =>
        Validator.ValidateObject(request, new ValidationContext(request), validateAllProperties: true);

    private static async Task<Scenario> InitializeAsync(string connectionString)
    {
        await using var context = CreateContext(connectionString, null);
        await context.Database.MigrateAsync();
        var tenant = Tenant.Create("Service test tenant", $"service-{Guid.NewGuid():N}");
        var email = $"employee-{Guid.NewGuid():N}@ayarla.test";
        var user = new AppUser
        {
            FirstName = "Test",
            LastName = "Employee",
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            PasswordHash = "integration-test"
        };
        var employee = Employee.Create(tenant.Id, user.Id, "Test specialist");
        context.AddRange(tenant, user, employee);
        await context.SaveChangesAsync();
        return new Scenario(tenant.Id, user.Id, employee.Id);
    }

    private static async Task AssertPersistedAsync(
        string connectionString, Scenario scenario, Guid id, decimal price)
    {
        await using var context = CreateContext(connectionString, scenario.TenantId);
        var service = await context.EmployeeServices.AsNoTracking()
            .SingleAsync(item => item.Id == id);
        Assert.Equal(scenario.TenantId, service.TenantId);
        Assert.Equal(scenario.EmployeeId, service.EmployeeId);
        Assert.Equal(ServiceApprovalStatus.Approved, service.ApprovalStatus);
        Assert.Equal(30, service.DurationInMinutes);
        Assert.Equal(15, service.BufferInMinutes);
        Assert.Equal(price, service.Price);
        Assert.True(service.IsActive);
    }

    private static string CreateIsolatedConnectionString()
    {
        var server = Environment.GetEnvironmentVariable("AYARLA_TEST_SQLSERVER")
            ?? throw new InvalidOperationException("AYARLA_TEST_SQLSERVER is required.");
        return new SqlConnectionStringBuilder(server)
        {
            InitialCatalog = $"{DatabasePrefix}{Guid.NewGuid():N}"
        }.ConnectionString;
    }

    private static AppDbContext CreateContext(string connectionString, Guid? tenantId) =>
        new(new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlServer(connectionString, sql => sql.UseNetTopologySuite()).Options,
            new TestTenantService(tenantId));

    private static async Task DeleteIsolatedDatabaseAsync(string connectionString)
    {
        var database = new SqlConnectionStringBuilder(connectionString).InitialCatalog;
        if (!database.StartsWith(DatabasePrefix, StringComparison.Ordinal) ||
            !Guid.TryParseExact(database[DatabasePrefix.Length..], "N", out _))
        {
            throw new InvalidOperationException("Refusing to delete a non-test database.");
        }

        await using var context = CreateContext(connectionString, null);
        await context.Database.EnsureDeletedAsync();
    }

    private sealed record Scenario(Guid TenantId, Guid UserId, Guid EmployeeId);

    private sealed class TestTenantService(Guid? tenantId) : ITenantService
    {
        public Guid? GetTenantId() => tenantId;
    }

    private sealed class TurkishCultureScope : IDisposable
    {
        private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
        private readonly CultureInfo _uiCulture = CultureInfo.CurrentUICulture;

        public TurkishCultureScope()
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("tr-TR");
        }

        public void Dispose()
        {
            CultureInfo.CurrentCulture = _culture;
            CultureInfo.CurrentUICulture = _uiCulture;
        }
    }
}

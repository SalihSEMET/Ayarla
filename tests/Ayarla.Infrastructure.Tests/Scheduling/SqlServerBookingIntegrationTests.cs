using Ayarla.Application.DTOs.Appointment;
using Ayarla.Application.Interfaces;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.Infrastructure.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using EmployeeServiceEntity = Ayarla.Domain.Entities.Tenant.EmployeeService;

namespace Ayarla.Infrastructure.Tests.Scheduling;

public sealed class SqlServerBookingIntegrationTests
{
    private const string ConnectionStringVariable = "AYARLA_TEST_SQLSERVER";
    private static readonly DateTimeOffset Now = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [SqlServerFact]
    public async Task Tenant_filters_and_booking_lock_are_enforced_on_sql_server()
    {
        var serverConnectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable)
            ?? throw new InvalidOperationException(
                $"{ConnectionStringVariable} was removed after test discovery.");

        var databaseConnectionString = CreateIsolatedDatabaseConnectionString(serverConnectionString);
        try
        {
            var scenario = await InitializeScenarioAsync(databaseConnectionString);

            await AssertTenantIsolationAsync(databaseConnectionString, scenario);
            await AssertConcurrentBookingAsync(databaseConnectionString, scenario);
        }
        finally
        {
            await using var cleanup = CreateContext(databaseConnectionString, null);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    private static async Task<BookingScenario> InitializeScenarioAsync(string connectionString)
    {
        await using var context = CreateContext(connectionString, null);
        await context.Database.MigrateAsync();

        var firstTenant = Tenant.Create("First Tenant", $"first-{Guid.CreateVersion7():N}");
        var secondTenant = Tenant.Create("Second Tenant", $"second-{Guid.CreateVersion7():N}");
        var owner = CreateUser("owner@ayarla.test");
        var firstEmployeeUser = CreateUser("first-employee@ayarla.test");
        var secondEmployeeUser = CreateUser("second-employee@ayarla.test");
        var firstCustomer = CreateUser("first-customer@ayarla.test");
        var secondCustomer = CreateUser("second-customer@ayarla.test");
        var firstEmployee = Employee.Create(firstTenant.Id, firstEmployeeUser.Id, "Barber");
        var secondEmployee = Employee.Create(secondTenant.Id, secondEmployeeUser.Id, "Stylist");
        var service = EmployeeServiceEntity.CreateApproved(
            firstTenant.Id,
            firstEmployee.Id,
            "Haircut",
            30,
            15,
            500m);
        var schedule = EmployeeSchedule.Create(
            firstTenant.Id,
            firstEmployee.Id,
            new DateOnly(2030, 1, 2),
            new TimeOnly(10, 0),
            new TimeOnly(12, 0));

        context.AddRange(
            firstTenant,
            secondTenant,
            owner,
            firstEmployeeUser,
            secondEmployeeUser,
            firstCustomer,
            secondCustomer,
            new Business
            {
                TenantId = firstTenant.Id,
                OwnerId = owner.Id,
                Name = "First Business",
                Category = "Barber",
                Location = new Point(29.03, 40.99) { SRID = 4326 },
                City = "Istanbul",
                District = "Kadikoy",
                Neighborhood = "Caferaga",
                Street = "Test Street",
                AddressDetail = "1",
                TimeZoneId = "Europe/Istanbul"
            },
            new Business
            {
                TenantId = secondTenant.Id,
                OwnerId = owner.Id,
                Name = "Second Business",
                Category = "Salon",
                Location = new Point(29.00, 41.04) { SRID = 4326 },
                City = "Istanbul",
                District = "Besiktas",
                Neighborhood = "Sinanpasa",
                Street = "Test Street",
                AddressDetail = "2",
                TimeZoneId = "Europe/Istanbul"
            },
            firstEmployee,
            secondEmployee,
            service,
            schedule);
        await context.SaveChangesAsync();

        return new BookingScenario(
            firstTenant.Id,
            secondTenant.Id,
            firstEmployee.Id,
            service.Id,
            firstCustomer.Id,
            secondCustomer.Id);
    }

    private static async Task AssertTenantIsolationAsync(
        string connectionString,
        BookingScenario scenario)
    {
        await using var firstTenantContext = CreateContext(connectionString, scenario.FirstTenantId);
        await using var secondTenantContext = CreateContext(connectionString, scenario.SecondTenantId);
        await using var missingTenantContext = CreateContext(connectionString, null);

        var firstTenantEmployees = await firstTenantContext.Employees.AsNoTracking().ToListAsync();
        var secondTenantEmployees = await secondTenantContext.Employees.AsNoTracking().ToListAsync();

        Assert.Single(firstTenantEmployees);
        Assert.All(firstTenantEmployees, employee => Assert.Equal(scenario.FirstTenantId, employee.TenantId));
        Assert.Single(secondTenantEmployees);
        Assert.All(secondTenantEmployees, employee => Assert.Equal(scenario.SecondTenantId, employee.TenantId));
        Assert.Empty(await missingTenantContext.Employees.AsNoTracking().ToListAsync());
    }

    private static async Task AssertConcurrentBookingAsync(
        string connectionString,
        BookingScenario scenario)
    {
        await using var firstContext = CreateContext(connectionString, null);
        await using var secondContext = CreateContext(connectionString, null);
        var firstManager = new AppointmentManager(firstContext, new FixedTimeProvider(Now));
        var secondManager = new AppointmentManager(secondContext, new FixedTimeProvider(Now));
        var request = new CreateAppointmentDto
        {
            TenantId = scenario.FirstTenantId,
            EmployeeId = scenario.EmployeeId,
            EmployeeServiceId = scenario.ServiceId,
            StartAt = new DateTimeOffset(2030, 1, 2, 7, 0, 0, TimeSpan.Zero)
        };

        var outcomes = await Task.WhenAll(
            TryBookAsync(firstManager, scenario.FirstCustomerId, request),
            TryBookAsync(secondManager, scenario.SecondCustomerId, request));

        Assert.Single(outcomes, outcome => outcome is null);
        Assert.Single(outcomes, outcome => outcome is InvalidOperationException);

        await using var verification = CreateContext(connectionString, null);
        var appointments = await verification.Appointments
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(appointment =>
                appointment.TenantId == scenario.FirstTenantId &&
                appointment.EmployeeId == scenario.EmployeeId)
            .ToListAsync();
        var appointment = Assert.Single(appointments);
        Assert.Equal(request.StartAt.UtcDateTime, appointment.StartAtUtc);
        Assert.Equal(DateTimeKind.Utc, appointment.StartAtUtc.Kind);
        Assert.Equal(DateTimeKind.Utc, appointment.EndAtUtc.Kind);
        Assert.Equal(DateTimeKind.Utc, appointment.ReservedUntilUtc.Kind);
    }

    private static async Task<Exception?> TryBookAsync(
        AppointmentManager manager,
        Guid customerId,
        CreateAppointmentDto request)
    {
        try
        {
            await manager.CreateAppointmentAsync(customerId, request);
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    private static AppUser CreateUser(string email) => new()
    {
        FirstName = "Test",
        LastName = "User",
        Email = email,
        NormalizedEmail = email.ToUpperInvariant(),
        PasswordHash = "integration-test"
    };

    private static string CreateIsolatedDatabaseConnectionString(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString)
        {
            InitialCatalog = $"Ayarla_Phase2_{Guid.NewGuid():N}"
        };
        return builder.ConnectionString;
    }

    private static AppDbContext CreateContext(string connectionString, Guid? tenantId)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(connectionString, sqlServer => sqlServer.UseNetTopologySuite())
            .Options;
        return new AppDbContext(options, new TestTenantService(tenantId));
    }

    private sealed record BookingScenario(
        Guid FirstTenantId,
        Guid SecondTenantId,
        Guid EmployeeId,
        Guid ServiceId,
        Guid FirstCustomerId,
        Guid SecondCustomerId);

    private sealed class TestTenantService : ITenantService
    {
        private readonly Guid? _tenantId;

        public TestTenantService(Guid? tenantId)
        {
            _tenantId = tenantId;
        }

        public Guid? GetTenantId() => _tenantId;
    }

    private sealed class FixedTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset _utcNow;

        public FixedTimeProvider(DateTimeOffset utcNow)
        {
            _utcNow = utcNow;
        }

        public override DateTimeOffset GetUtcNow() => _utcNow;
    }
}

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

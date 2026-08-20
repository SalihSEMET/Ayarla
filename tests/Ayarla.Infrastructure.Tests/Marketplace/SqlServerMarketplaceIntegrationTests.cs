using Ayarla.Application.DTOs.Business;
using Ayarla.Application.DTOs.Discovery;
using Ayarla.Application.Interfaces;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.Infrastructure.Services;
using Ayarla.Infrastructure.Tests.Scheduling;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using EmployeeServiceEntity = Ayarla.Domain.Entities.Tenant.EmployeeService;

namespace Ayarla.Infrastructure.Tests.Marketplace;

public sealed class SqlServerMarketplaceIntegrationTests
{
    private const string ConnectionStringVariable = "AYARLA_TEST_SQLSERVER";
    private static readonly DateTimeOffset Now = new(2030, 1, 7, 9, 0, 0, TimeSpan.Zero);

    [SqlServerFact]
    public async Task Spatial_search_open_filter_and_pagination_run_on_sql_server()
    {
        var serverConnectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable)
            ?? throw new InvalidOperationException(
                $"{ConnectionStringVariable} was removed after test discovery.");
        var databaseConnectionString = CreateIsolatedDatabaseConnectionString(serverConnectionString);

        try
        {
            var scenario = await InitializeScenarioAsync(databaseConnectionString);
            await ConfigureOpeningHoursAsync(databaseConnectionString, scenario);
            await AssertSpatialIndexExistsAsync(databaseConnectionString);
            await AssertDiscoveryQueriesAsync(databaseConnectionString, scenario);
        }
        finally
        {
            await using var cleanup = CreateContext(databaseConnectionString, null);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    private static async Task<MarketplaceScenario> InitializeScenarioAsync(string connectionString)
    {
        await using var context = CreateContext(connectionString, null);
        await context.Database.MigrateAsync();

        var owner = CreateUser("marketplace-owner@ayarla.test");
        var employeeUser = CreateUser("marketplace-employee@ayarla.test");
        var openTenant = Tenant.Create("Open Tenant", $"open-{Guid.CreateVersion7():N}");
        var closedTenant = Tenant.Create("Closed Tenant", $"closed-{Guid.CreateVersion7():N}");
        var farTenant = Tenant.Create("Far Tenant", $"far-{Guid.CreateVersion7():N}");
        var openBusiness = CreateBusiness(
            openTenant,
            owner,
            "Open Barber",
            longitude: 29.0270,
            latitude: 40.9910,
            averageRating: 4.5,
            reviewCount: 12);
        var closedBusiness = CreateBusiness(
            closedTenant,
            owner,
            "Closed Salon",
            longitude: 29.0300,
            latitude: 40.9930,
            averageRating: 4.9,
            reviewCount: 30);
        var farBusiness = CreateBusiness(
            farTenant,
            owner,
            "Far Spa",
            longitude: 29.2500,
            latitude: 41.1000,
            averageRating: 5,
            reviewCount: 50);
        var employee = Employee.Create(openTenant.Id, employeeUser.Id, "Senior Barber");
        var approvedService = EmployeeServiceEntity.CreateApproved(
            openTenant.Id,
            employee.Id,
            "Haircut",
            30,
            10,
            750m);
        var pendingService = EmployeeServiceEntity.Propose(
            openTenant.Id,
            employee.Id,
            "Beard Trim",
            20,
            5);

        context.AddRange(
            owner,
            employeeUser,
            openTenant,
            closedTenant,
            farTenant,
            openBusiness,
            closedBusiness,
            farBusiness,
            employee,
            approvedService,
            pendingService);
        await context.SaveChangesAsync();

        return new MarketplaceScenario(
            openTenant.Id,
            closedTenant.Id,
            farTenant.Id,
            openBusiness.Id,
            closedBusiness.Id,
            employee.Id,
            approvedService.Id);
    }

    private static async Task ConfigureOpeningHoursAsync(
        string connectionString,
        MarketplaceScenario scenario)
    {
        await ReplaceOpeningHoursAsync(
            connectionString,
            scenario.OpenTenantId,
            CreateWeek(DayOfWeek.Monday, isOpen: true));
        await ReplaceOpeningHoursAsync(
            connectionString,
            scenario.ClosedTenantId,
            CreateWeek(openDay: null, isOpen: false));
        await ReplaceOpeningHoursAsync(
            connectionString,
            scenario.FarTenantId,
            CreateWeek(DayOfWeek.Monday, isOpen: true));
    }

    private static async Task ReplaceOpeningHoursAsync(
        string connectionString,
        Guid tenantId,
        UpdateBusinessOpeningHoursDto request)
    {
        await using var context = CreateContext(connectionString, tenantId);
        var manager = new BusinessProfileManager(context, new FixedTimeProvider(Now));
        await manager.ReplaceOpeningHoursAsync(request);
        Assert.Equal(7, await context.BusinessOpeningHours.CountAsync(item =>
            item.Business.TenantId == tenantId));
    }

    private static async Task AssertSpatialIndexExistsAsync(string connectionString)
    {
        await using var context = CreateContext(connectionString, null);
        await context.Database.OpenConnectionAsync();
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = """
            SELECT COUNT(*)
            FROM sys.spatial_indexes
            WHERE [name] = N'IX_Businesses_Location'
              AND [object_id] = OBJECT_ID(N'[dbo].[Businesses]');
            """;
        var count = Convert.ToInt32(await command.ExecuteScalarAsync());
        Assert.Equal(1, count);
    }

    private static async Task AssertDiscoveryQueriesAsync(
        string connectionString,
        MarketplaceScenario scenario)
    {
        await using var context = CreateContext(connectionString, null);
        var manager = new DiscoveryManager(context, new FixedTimeProvider(Now));
        var openResult = await manager.SearchBusinessesAsync(new BusinessSearchRequestDto
        {
            City = "Istanbul",
            Latitude = 40.9900,
            Longitude = 29.0260,
            RadiusKilometers = 5,
            OpenNow = true,
            Sort = BusinessSortOption.Distance
        });

        var openBusiness = Assert.Single(openResult.Items);
        Assert.Equal(scenario.OpenBusinessId, openBusiness.BusinessId);
        Assert.True(openBusiness.IsOpenNow);
        Assert.InRange(openBusiness.DistanceKilometers!.Value, 0, 1);

        var ratingResult = await manager.SearchBusinessesAsync(new BusinessSearchRequestDto
        {
            City = "Istanbul",
            Latitude = 40.9900,
            Longitude = 29.0260,
            RadiusKilometers = 5,
            Sort = BusinessSortOption.Rating,
            Page = 1,
            PageSize = 1
        });

        Assert.Equal(2, ratingResult.TotalCount);
        Assert.Equal(2, ratingResult.TotalPages);
        var highestRated = Assert.Single(ratingResult.Items);
        Assert.Equal(scenario.ClosedBusinessId, highestRated.BusinessId);
        Assert.False(highestRated.IsOpenNow);

        var detail = await manager.GetBusinessDetailAsync(scenario.OpenBusinessId);
        Assert.Equal(scenario.OpenBusinessId, detail.BusinessId);
        Assert.Equal(7, detail.OpeningHours.Count);
        Assert.True(detail.IsOpenNow);
        var employee = Assert.Single(detail.Employees);
        Assert.Equal(scenario.EmployeeId, employee.Id);
        var service = Assert.Single(employee.Services);
        Assert.Equal(scenario.ApprovedServiceId, service.Id);
        Assert.Equal(10, service.BufferInMinutes);
    }

    private static UpdateBusinessOpeningHoursDto CreateWeek(
        DayOfWeek? openDay,
        bool isOpen) => new()
    {
        Days = Enum.GetValues<DayOfWeek>()
            .Select(day => day == openDay && isOpen
                ? new BusinessOpeningHourInputDto
                {
                    DayOfWeek = day,
                    OpensAt = new TimeOnly(9, 0),
                    ClosesAt = new TimeOnly(18, 0)
                }
                : new BusinessOpeningHourInputDto
                {
                    DayOfWeek = day,
                    IsClosed = true
                })
            .ToList()
    };

    private static Business CreateBusiness(
        Tenant tenant,
        AppUser owner,
        string name,
        double longitude,
        double latitude,
        double averageRating,
        int reviewCount) => new()
    {
        TenantId = tenant.Id,
        OwnerId = owner.Id,
        Name = name,
        Category = "Personal Care",
        Location = new Point(longitude, latitude) { SRID = 4326 },
        City = "Istanbul",
        District = "Kadikoy",
        Neighborhood = "Caferaga",
        Street = "Test Street",
        AddressDetail = "1",
        TimeZoneId = "Europe/Istanbul",
        AverageRating = averageRating,
        ReviewCount = reviewCount
    };

    private static AppUser CreateUser(string email) => new()
    {
        FirstName = "Marketplace",
        LastName = "Owner",
        Email = email,
        NormalizedEmail = email.ToUpperInvariant(),
        PasswordHash = "integration-test"
    };

    private static string CreateIsolatedDatabaseConnectionString(string connectionString)
    {
        var builder = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connectionString)
        {
            InitialCatalog = $"Ayarla_Phase3_{Guid.NewGuid():N}"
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

    private sealed record MarketplaceScenario(
        Guid OpenTenantId,
        Guid ClosedTenantId,
        Guid FarTenantId,
        Guid OpenBusinessId,
        Guid ClosedBusinessId,
        Guid EmployeeId,
        Guid ApprovedServiceId);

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

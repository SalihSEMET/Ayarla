using Ayarla.Application.DTOs.Business;
using Ayarla.Application.DTOs.Discovery;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Exceptions;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.Infrastructure.Services;
using Ayarla.Infrastructure.Tests;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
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
            await AssertPlatformAdminQueriesAsync(databaseConnectionString, scenario);
            await AssertFavoriteDiscoveryQueriesAsync(databaseConnectionString, scenario);
        }
        finally
        {
            await using var cleanup = CreateContext(databaseConnectionString, null);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    [SqlServerFact]
    public async Task Spatial_migration_preserves_legacy_business_coordinates_and_rating()
    {
        var serverConnectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable)
            ?? throw new InvalidOperationException(
                $"{ConnectionStringVariable} was removed after test discovery.");
        var databaseConnectionString = CreateIsolatedDatabaseConnectionString(serverConnectionString);

        try
        {
            await using var context = CreateContext(databaseConnectionString, null);
            var migrator = context.GetService<IMigrator>();
            await migrator.MigrateAsync("20260819215927_AddConcurrencySafeBookingCore");

            var tenantId = Guid.CreateVersion7();
            var ownerId = Guid.CreateVersion7();
            var businessId = Guid.CreateVersion7();
            var createdAt = new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var latitude = 40.991234;
            var longitude = 29.027654;
            var averageRating = 4.75;
            var tenantName = "Legacy Tenant";
            var tenantSlug = $"legacy-{Guid.CreateVersion7():N}";
            var firstName = "Legacy";
            var lastName = "Owner";
            var email = $"legacy-{Guid.CreateVersion7():N}@ayarla.test";
            var passwordHash = "integration-test";
            var businessName = "Legacy Business";
            var category = "Personal Care";
            var city = "Istanbul";
            var district = "Kadikoy";
            var neighborhood = "Caferaga";
            var street = "Legacy Street";
            var addressDetail = "1";
            var timeZoneId = "Europe/Istanbul";

            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO [dbo].[Tenants]
                    ([Id], [Name], [Slug], [SubscriptionPlan], [CreatedAt], [UpdatedAt], [IsActive])
                VALUES
                    ({tenantId}, {tenantName}, {tenantSlug}, {0}, {createdAt}, {null}, {true});

                INSERT INTO [dbo].[Users]
                    ([Id], [FirstName], [LastName], [Email], [PasswordHash], [NormalizedEmail],
                     [CreatedAt], [UpdatedAt], [IsActive])
                VALUES
                    ({ownerId}, {firstName}, {lastName}, {email}, {passwordHash}, {email.ToUpperInvariant()},
                     {createdAt}, {null}, {true});

                INSERT INTO [dbo].[Businesses]
                    ([Id], [TenantId], [OwnerId], [Name], [Category], [Latitude], [Longitude],
                     [City], [District], [Neighborhood], [Street], [AddressDetail], [TimeZoneId],
                     [LogoUrl], [AvarageRating], [SubscriptionPlan], [CreatedAt], [UpdatedAt], [IsActive])
                VALUES
                    ({businessId}, {tenantId}, {ownerId}, {businessName}, {category}, {latitude}, {longitude},
                     {city}, {district}, {neighborhood}, {street}, {addressDetail}, {timeZoneId},
                     {null}, {averageRating}, {0}, {createdAt}, {null}, {true});
                """);

            await migrator.MigrateAsync();

            var business = await context.Businesses
                .AsNoTracking()
                .SingleAsync(item => item.Id == businessId);
            Assert.Equal(latitude, business.Location.Y, 6);
            Assert.Equal(longitude, business.Location.X, 6);
            Assert.Equal(4326, business.Location.SRID);
            Assert.Equal(averageRating, business.AverageRating, 6);
            Assert.Equal(0, business.ReviewCount);
            await AssertSpatialIndexExistsAsync(databaseConnectionString);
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
        var otherEmployeeUser = CreateUser("marketplace-other-employee@ayarla.test");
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
        var otherEmployee = Employee.Create(closedTenant.Id, otherEmployeeUser.Id, "Stylist");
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
        var otherService = EmployeeServiceEntity.CreateApproved(
            closedTenant.Id,
            otherEmployee.Id,
            "Hair Styling",
            45,
            5,
            900m);

        context.AddRange(
            owner,
            employeeUser,
            otherEmployeeUser,
            openTenant,
            closedTenant,
            farTenant,
            openBusiness,
            closedBusiness,
            farBusiness,
            employee,
            otherEmployee,
            approvedService,
            pendingService,
            otherService);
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
        var profile = await manager.GetProfileAsync();
        Assert.Equal(tenantId, await context.Businesses
            .Where(business => business.Id == profile.BusinessId)
            .Select(business => business.TenantId)
            .SingleAsync());
        Assert.Equal(7, profile.OpeningHours.Count);
        Assert.Equal(
            Enum.GetValues<DayOfWeek>(),
            profile.OpeningHours.Select(day => day.DayOfWeek).ToArray());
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

    // Deferred specification: shares the isolated fixture; no real customer data is touched.
    private static async Task AssertFavoriteDiscoveryQueriesAsync(string connectionString, MarketplaceScenario scenario)
    {
        await using var context = CreateContext(connectionString, null);
        var customer = CreateUser("favorites-customer@ayarla.test");
        var other = CreateUser("favorites-other@ayarla.test");
        var far = await context.Businesses.SingleAsync(b => b.TenantId == scenario.FarTenantId);
        context.AddRange(customer, other,
            UserRoleAssignment.Create(customer.Id, UserRole.Customer),
            UserRoleAssignment.Create(other.Id, UserRole.Customer),
            new CustomerBusinessBookmark { UserId = customer.Id, BusinessId = scenario.OpenBusinessId, IsFavorite = true },
            new CustomerBusinessBookmark { UserId = customer.Id, BusinessId = scenario.ClosedBusinessId, IsFavorite = true },
            new CustomerBusinessBookmark { UserId = customer.Id, BusinessId = far.Id, IsFavorite = false, ViewedAtUtc = Now.UtcDateTime },
            new CustomerBusinessBookmark { UserId = other.Id, BusinessId = far.Id, IsFavorite = true });
        await context.SaveChangesAsync();
        var manager = new DiscoveryManager(context, new FixedTimeProvider(Now));

        var page = await manager.SearchFavoriteBusinessesAsync(customer.Id, new() { PageSize = 1, Sort = BusinessSortOption.Rating });
        Assert.Equal(2, page.TotalCount);
        Assert.Equal(2, page.TotalPages);
        Assert.Equal(scenario.ClosedBusinessId, Assert.Single(page.Items).BusinessId);
        var nextPage = await manager.SearchFavoriteBusinessesAsync(customer.Id, new() { Page = 2, PageSize = 1, Sort = BusinessSortOption.Rating });
        Assert.Equal(scenario.OpenBusinessId, Assert.Single(nextPage.Items).BusinessId);
        var theirs = await manager.SearchFavoriteBusinessesAsync(other.Id, new());
        Assert.Equal(far.Id, Assert.Single(theirs.Items).BusinessId);
        var filtered = await manager.SearchFavoriteBusinessesAsync(customer.Id, new()
        {
            Search = "barber", City = "Istanbul", District = "Kadikoy", MinimumRating = 4,
            Latitude = 40.9900, Longitude = 29.0260, RadiusKilometers = 5,
            OpenNow = true, Sort = BusinessSortOption.Distance
        });
        Assert.Equal(scenario.OpenBusinessId, Assert.Single(filtered.Items).BusinessId);
        Assert.True(filtered.Items[0].IsOpenNow);
        Assert.InRange(filtered.Items[0].DistanceKilometers!.Value, 0, 1);
        Assert.Empty((await manager.SearchFavoriteBusinessesAsync(customer.Id, new() { MinimumRating = 5 })).Items);
        Assert.Empty((await manager.SearchFavoriteBusinessesAsync(customer.Id, new() { CategoryId = "spa" })).Items);
        await Assert.ThrowsAsync<ForbiddenException>(() => manager.SearchFavoriteBusinessesAsync(Guid.NewGuid(), new()));
        await Assert.ThrowsAsync<RequestValidationException>(() => manager.SearchFavoriteBusinessesAsync(customer.Id, new() { PageSize = 51 }));

        var bookmark = await context.CustomerBusinessBookmarks.SingleAsync(x => x.UserId == customer.Id && x.BusinessId == scenario.OpenBusinessId);
        bookmark.IsFavorite = false;
        await context.SaveChangesAsync();
        Assert.Equal(scenario.ClosedBusinessId, Assert.Single((await manager.SearchFavoriteBusinessesAsync(customer.Id, new())).Items).BusinessId);
        await context.Tenants.Where(x => x.Id == scenario.ClosedTenantId).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, false));
        Assert.Empty((await manager.SearchFavoriteBusinessesAsync(customer.Id, new())).Items);
        await context.Users.Where(x => x.Id == other.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsTrustSuspended, true));
        await Assert.ThrowsAsync<ForbiddenException>(() => manager.SearchFavoriteBusinessesAsync(other.Id, new()));
    }

    private static async Task AssertPlatformAdminQueriesAsync(
        string connectionString,
        MarketplaceScenario scenario)
    {
        await using var context = CreateContext(connectionString, null);
        var manager = new PlatformAdminService(context);

        var summary = await manager.GetSummaryAsync();
        Assert.Equal(3, summary.ActiveBusinesses);
        Assert.Equal(3, summary.ActiveUsers);
        Assert.Equal(0, summary.TotalAppointments);

        var businesses = await manager.GetBusinessesAsync();
        Assert.Equal(3, businesses.Count);
        var openBusiness = Assert.Single(
            businesses,
            business => business.BusinessId == scenario.OpenBusinessId);
        Assert.Equal(1, openBusiness.EmployeeCount);
        Assert.Equal(0, openBusiness.AppointmentCount);
        Assert.Equal("marketplace-owner@ayarla.test", openBusiness.OwnerEmail);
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
        VerificationStatus = Ayarla.Domain.Enums.BusinessVerificationStatus.Verified,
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

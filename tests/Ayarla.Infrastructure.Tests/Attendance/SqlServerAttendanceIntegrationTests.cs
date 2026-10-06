using Ayarla.Application.Interfaces;
using Ayarla.Application.DTOs.Attendance;
using Ayarla.Application.Exceptions;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Attendance;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.Infrastructure.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace Ayarla.Infrastructure.Tests.Attendance;

public sealed class SqlServerAttendanceIntegrationTests
{
    private const string ConnectionStringVariable = "AYARLA_TEST_SQLSERVER";
    private static readonly DateTimeOffset Now = new(
        2030,
        1,
        1,
        8,
        0,
        17,
        TimeSpan.Zero);

    [SqlServerFact]
    public async Task Qr_scan_is_tenant_bound_replay_safe_and_concurrency_serialized()
    {
        var serverConnectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable)
            ?? throw new InvalidOperationException(
                $"{ConnectionStringVariable} was removed after test discovery.");
        var connectionString = CreateIsolatedDatabaseConnectionString(serverConnectionString);

        try
        {
            var scenario = await InitializeScenarioAsync(connectionString);
            var timeProvider = new MutableTimeProvider(Now);
            var tokenProvider = CreateTokenProvider(timeProvider);
            var checkInToken = tokenProvider.Issue(scenario.FirstBusinessId).Token;

            await using var firstContext = CreateContext(connectionString, scenario.FirstTenantId);
            await using var secondContext = CreateContext(connectionString, scenario.FirstTenantId);
            var outcomes = await Task.WhenAll(
                TryScanAsync(
                    new AttendanceManager(firstContext, tokenProvider, timeProvider),
                    scenario.EmployeeUserId,
                    checkInToken),
                TryScanAsync(
                    new AttendanceManager(secondContext, tokenProvider, timeProvider),
                    scenario.EmployeeUserId,
                    checkInToken));

            var successfulCheckIn = Assert.Single(outcomes, outcome => outcome.Result is not null);
            Assert.Equal(AttendanceAction.CheckIn, successfulCheckIn.Result!.Action);
            Assert.Single(outcomes, outcome => outcome.Exception is ConflictException);

            await using (var crossTenantContext = CreateContext(connectionString, scenario.FirstTenantId))
            {
                var crossTenantManager = new AttendanceManager(
                    crossTenantContext,
                    tokenProvider,
                    timeProvider);
                var otherBusinessToken = tokenProvider.Issue(scenario.SecondBusinessId).Token;
                await Assert.ThrowsAsync<ForbiddenException>(() =>
                    crossTenantManager.ScanAsync(scenario.EmployeeUserId, otherBusinessToken));
            }

            timeProvider.UtcNow = Now.AddSeconds(30);
            var checkOutToken = tokenProvider.Issue(scenario.FirstBusinessId).Token;
            await using (var checkOutContext = CreateContext(connectionString, scenario.FirstTenantId))
            {
                var result = await new AttendanceManager(
                        checkOutContext,
                        tokenProvider,
                        timeProvider)
                    .ScanAsync(scenario.EmployeeUserId, checkOutToken);
                Assert.Equal(AttendanceAction.CheckOut, result.Action);
                Assert.NotNull(result.CheckedOutAtUtc);
            }

            await using var verification = CreateContext(connectionString, null);
            var shift = Assert.Single(await verification.AttendanceShifts
                .IgnoreQueryFilters()
                .AsNoTracking()
                .ToListAsync());
            Assert.NotNull(shift.CheckedOutAtUtc);
            var scans = await verification.AttendanceScans
                .IgnoreQueryFilters()
                .AsNoTracking()
                .OrderBy(scan => scan.ScannedAtUtc)
                .ToListAsync();
            Assert.Equal(2, scans.Count);
            Assert.Equal(
                [AttendanceAction.CheckIn, AttendanceAction.CheckOut],
                scans.Select(scan => scan.Action).ToArray());
        }
        finally
        {
            await using var cleanup = CreateContext(connectionString, null);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    private static async Task<AttendanceScenario> InitializeScenarioAsync(string connectionString)
    {
        await using var context = CreateContext(connectionString, null);
        await context.Database.MigrateAsync();

        var firstTenant = Tenant.Create("Attendance Tenant", $"attendance-{Guid.CreateVersion7():N}");
        var secondTenant = Tenant.Create("Other Tenant", $"other-{Guid.CreateVersion7():N}");
        var owner = CreateUser("attendance-owner@ayarla.test");
        var employeeUser = CreateUser("attendance-employee@ayarla.test");
        var employee = Employee.Create(firstTenant.Id, employeeUser.Id, "Barber");
        var firstBusiness = CreateBusiness(firstTenant.Id, owner.Id, "Attendance Business");
        var secondBusiness = CreateBusiness(secondTenant.Id, owner.Id, "Other Business");

        context.AddRange(
            firstTenant,
            secondTenant,
            owner,
            employeeUser,
            employee,
            firstBusiness,
            secondBusiness);
        await context.SaveChangesAsync();
        return new AttendanceScenario(
            firstTenant.Id,
            firstBusiness.Id,
            secondBusiness.Id,
            employeeUser.Id);
    }

    private static Business CreateBusiness(Guid tenantId, Guid ownerId, string name) => new()
    {
        TenantId = tenantId,
        OwnerId = ownerId,
        VerificationStatus = Ayarla.Domain.Enums.BusinessVerificationStatus.Verified,
        Name = name,
        Category = "Personal Care",
        Location = new Point(29.03, 40.99) { SRID = 4326 },
        City = "Istanbul",
        District = "Kadikoy",
        Neighborhood = "Caferaga",
        Street = "Test Street",
        AddressDetail = "1",
        TimeZoneId = "Europe/Istanbul"
    };

    private static AppUser CreateUser(string email) => new()
    {
        FirstName = "Attendance",
        LastName = "User",
        Email = email,
        NormalizedEmail = email.ToUpperInvariant(),
        PasswordHash = "integration-test"
    };

    private static async Task<ScanOutcome> TryScanAsync(
        AttendanceManager manager,
        Guid userId,
        string token)
    {
        try
        {
            return new ScanOutcome(await manager.ScanAsync(userId, token), null);
        }
        catch (Exception exception)
        {
            return new ScanOutcome(null, exception);
        }
    }

    private static HmacAttendanceQrTokenProvider CreateTokenProvider(TimeProvider timeProvider) =>
        new(
            new AttendanceQrOptions
            {
                SigningKey = "phase-four-attendance-sql-signing-key-2026",
                RefreshIntervalSeconds = 30,
                TokenLifetimeSeconds = 45,
                AllowedClockSkewSeconds = 5
            },
            timeProvider);

    private static string CreateIsolatedDatabaseConnectionString(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString)
        {
            InitialCatalog = $"Ayarla_Phase4_Attendance_{Guid.NewGuid():N}"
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

    private sealed record AttendanceScenario(
        Guid FirstTenantId,
        Guid FirstBusinessId,
        Guid SecondBusinessId,
        Guid EmployeeUserId);

    private sealed record ScanOutcome(
        AttendanceScanResultDto? Result,
        Exception? Exception);

    private sealed class TestTenantService : ITenantService
    {
        private readonly Guid? _tenantId;

        public TestTenantService(Guid? tenantId)
        {
            _tenantId = tenantId;
        }

        public Guid? GetTenantId() => _tenantId;
    }

    private sealed class MutableTimeProvider : TimeProvider
    {
        public MutableTimeProvider(DateTimeOffset utcNow)
        {
            UtcNow = utcNow;
        }

        public DateTimeOffset UtcNow { get; set; }

        public override DateTimeOffset GetUtcNow() => UtcNow;
    }
}

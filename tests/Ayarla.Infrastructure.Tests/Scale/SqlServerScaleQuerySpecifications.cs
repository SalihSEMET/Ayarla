using Ayarla.Application.DTOs.Common;
using Ayarla.Application.DTOs.Discovery;
using Ayarla.Application.Interfaces;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.Infrastructure.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace Ayarla.Infrastructure.Tests.Scale;

// Deferred: only CI or a later explicitly authorized test run may create these
// isolated fixtures. Nothing in this specification uses the development DB.
public sealed class SqlServerScaleQuerySpecifications
{
    [SqlServerFact]
    public async Task SqlOpenHoursCoverNormalOvernightAllDayClosureAndDstBoundaries()
    {
        await WithDatabaseAsync(async connection =>
        {
            var owner = User();
            await using var db = Context(connection);
            db.Users.Add(owner);
            var cases = new[]
            {
                new Scenario("UTC", "2030-01-02T09:00:00Z", true, "normal-start"),
                new Scenario("UTC", "2030-01-02T18:00:00Z", false, "normal-end"),
                new Scenario("UTC", "2030-01-02T01:00:00Z", true, "overnight"),
                new Scenario("UTC", "2030-01-02T02:00:00Z", false, "overnight-end"),
                new Scenario("UTC", "2030-01-02T23:59:59Z", true, "all-day"),
                new Scenario("UTC", "2030-01-02T10:00:00Z", false, "closed"),
                new Scenario("UTC", "2030-01-02T10:00:00Z", false, "closure-start"),
                new Scenario("UTC", "2030-01-02T11:00:00Z", true, "closure-end"),
                new Scenario("Europe/Berlin", "2026-03-29T01:30:00Z", false, "gap"),
                new Scenario("Europe/Berlin", "2026-03-29T01:30:00Z", true, "merged-gap"),
                new Scenario("Europe/Berlin", "2026-10-25T00:29:59Z", false, "overlap-before"),
                new Scenario("Europe/Berlin", "2026-10-25T00:30:00Z", true, "overlap-start"),
                new Scenario("Europe/Berlin", "2026-10-25T02:30:00Z", false, "overlap-end"),
                new Scenario("Asia/Kolkata", "2030-01-02T03:30:00Z", true, "non-hour-offset"),
                new Scenario("Invalid/Zone", "2030-01-02T10:00:00Z", false, "invalid-zone"),
            };
            foreach (var scenario in cases)
            {
                var tenant = Tenant.Create(scenario.Kind, $"scale-{Guid.NewGuid():N}");
                var business = Business(tenant, owner, scenario.Kind, scenario.Zone);
                var at = DateTimeOffset.Parse(scenario.At, System.Globalization.CultureInfo.InvariantCulture);
                var day = scenario.Zone == "Invalid/Zone" ? DayOfWeek.Wednesday :
                    TimeZoneInfo.ConvertTime(at, TimeZoneInfo.FindSystemTimeZoneById(scenario.Zone)).DayOfWeek;
                db.AddRange(tenant, business);
                if (scenario.Kind.StartsWith("overnight", StringComparison.Ordinal))
                    db.Add(BusinessOpeningHour.CreateOpen(business.Id, Previous(day), new(22, 0), new(2, 0)));
                else if (scenario.Kind == "all-day") db.Add(BusinessOpeningHour.CreateOpen24Hours(business.Id, day));
                else if (scenario.Kind == "closed") db.Add(BusinessOpeningHour.CreateClosed(business.Id, day));
                else if (scenario.Kind.Contains("gap") || scenario.Kind.StartsWith("overlap", StringComparison.Ordinal))
                {
                    db.Add(BusinessOpeningHour.CreateOpen(business.Id, day, new(2, 30),
                        scenario.Kind == "gap" ? new(4, 0) : scenario.Kind == "merged-gap" ? new(5, 0) : new(3, 30)));
                    if (scenario.Kind == "merged-gap")
                        db.Add(BusinessOpeningHour.CreateOpen(business.Id, Previous(day), new(22, 0), new(3, 30)));
                }
                else db.Add(BusinessOpeningHour.CreateOpen(business.Id, day, new(9, 0), new(18, 0)));
                if (scenario.Kind.StartsWith("closure", StringComparison.Ordinal))
                    db.Add(AvailabilityException.Create(tenant.Id, null, AvailabilityExceptionKind.BusinessClosure,
                        new(2030, 1, 2, 10, 0, 0, DateTimeKind.Utc), new(2030, 1, 2, 11, 0, 0, DateTimeKind.Utc), "Closed for maintenance"));
                await db.SaveChangesAsync();
                var filter = DiscoveryOpenFilter.Build(db, [scenario.Zone], at);
                Assert.Equal(scenario.Expected, await db.Businesses.Where(b => b.Id == business.Id).Where(filter).AnyAsync());
                var sql = db.Businesses.Where(filter).OrderBy(b => b.Id).Take(2).ToQueryString();
                if (scenario.Zone != "Invalid/Zone") Assert.Contains("[ops].[DiscoveryOpenAt]", sql);
                // The actual anonymous discovery query includes computed Turkish
                // filters, count, ordering and paging; EF must compose all in SQL.
                var page = await new DiscoveryManager(db, new Clock(at)).SearchBusinessesAsync(new()
                { City = "istanbul", Search = scenario.Kind, OpenNow = true, PageSize = 2 });
                Assert.Equal(scenario.Expected, page.Items.Any(b => b.BusinessId == business.Id));
            }
        });
    }

    [SqlServerFact]
    public async Task CursorUsesSqlGuidOrderingWithoutDuplicatesAndRejectsScopeReuse()
    {
        await WithDatabaseAsync(async connection =>
        {
            await using var db = Context(connection);
            var owner = User();
            var at = new DateTime(2030, 1, 2, 0, 0, 0, DateTimeKind.Utc);
            // Businesses have a unique tenant constraint: use generic cursor rows
            // from separate tenants, scope by the same actor, and another actor.
            db.Add(owner);
            for (var i = 0; i < 7; i++)
            {
                var t = Tenant.Create($"Cursor {i}", $"cursor-{Guid.NewGuid():N}");
                var b = Business(t, owner, $"Business {i}", "UTC");
                b.CreatedAt = at.AddTicks(i < 5 ? 0 : i);
                db.AddRange(t, b);
            }
            var otherOwner = User(); var otherTenant = Tenant.Create("Other", $"other-{Guid.NewGuid():N}");
            db.AddRange(otherOwner, otherTenant, Business(otherTenant, otherOwner, "Other", "UTC"));
            await db.SaveChangesAsync();
            var query = db.Businesses.AsNoTracking().Where(b => b.OwnerId == owner.Id);
            var expected = await query.OrderByDescending(b => b.CreatedAt).ThenByDescending(b => b.Id).Select(b => b.Id).ToListAsync();
            var seen = new List<Guid>(); string? cursor = null;
            do
            {
                var request = new CursorPageRequestDto { PageSize = 2, Cursor = cursor };
                var position = KeysetPagination.Decode(request, $"owner:{owner.Id}");
                var rows = await KeysetPagination.Seek(query, position, b => b.CreatedAt)
                    .OrderByDescending(b => b.CreatedAt).ThenByDescending(b => b.Id).Take(3).ToListAsync();
                var page = KeysetPagination.Page(rows, request, $"owner:{owner.Id}", b => b.CreatedAt, b => b.Id);
                seen.AddRange(page.Items.Select(b => b.Id)); cursor = page.NextCursor;
                if (cursor is not null) Assert.Throws<Ayarla.Application.Exceptions.RequestValidationException>(
                    () => KeysetPagination.Decode(new() { Cursor = cursor }, $"owner:{otherOwner.Id}"));
            } while (cursor is not null);
            Assert.Equal(expected, seen); Assert.Equal(7, seen.Distinct().Count());
        });
    }

    private static async Task WithDatabaseAsync(Func<string, Task> action)
    {
        var server = Environment.GetEnvironmentVariable("AYARLA_TEST_SQLSERVER") ?? throw new InvalidOperationException("Test server required.");
        var database = $"Ayarla_Scale10_{Guid.NewGuid():N}";
        var connection = new SqlConnectionStringBuilder(server) { InitialCatalog = database }.ConnectionString;
        try
        {
            await using (var db = Context(connection)) await db.Database.MigrateAsync();
            await action(connection);
        }
        finally
        {
            if (new SqlConnectionStringBuilder(connection).InitialCatalog != database || !database.StartsWith("Ayarla_Scale10_", StringComparison.Ordinal))
                throw new InvalidOperationException("Refusing cleanup of an unexpected database.");
            await using var db = Context(connection); await db.Database.EnsureDeletedAsync();
        }
    }

    [SqlServerFact]
    public async Task ModerationBatchesOnlyVisiblePageTargetsAndKeepsPrivateEvidenceAdminOnly()
    {
        await WithDatabaseAsync(async connection =>
        {
            await using var db = Context(connection);
            var actor = User(); var reporter = User(); var admin = User();
            db.AddRange(actor, reporter, admin, UserRoleAssignment.Create(admin.Id, UserRole.SuperAdmin));
            var incoming = new ModerationReport { ReporterId = reporter.Id, TargetKind = "User", TargetId = actor.Id,
                Reason = "Private reporter narrative", Status = "Resolved", Decision = "Suspend", DecisionReason = "Policy decision", IsActive = false };
            var mine = new ModerationReport { ReporterId = actor.Id, TargetKind = "User", TargetId = reporter.Id, Reason = "My report narrative" };
            var privateReport = new ModerationReport { ReporterId = reporter.Id, TargetKind = "User", TargetId = admin.Id, Reason = "Not actor's report" };
            db.AddRange(incoming, mine, privateReport); await db.SaveChangesAsync();
            var service = new ModerationService(db, TimeProvider.System);
            var visible = await service.ListPageAsync(actor.Id, false, new());
            Assert.Equal(2, visible.Items.Count);
            Assert.DoesNotContain(visible.Items, r => r.Id == privateReport.Id);
            Assert.All(visible.Items, r => Assert.Null(r.Evidence));
            var sanctioned = Assert.Single(visible.Items, r => r.Id == incoming.Id);
            Assert.NotEqual(incoming.Reason, sanctioned.Reason); Assert.True(sanctioned.CanAppeal);
            Assert.Equal(mine.Reason, Assert.Single(visible.Items, r => r.Id == mine.Id).Reason);
            var adminPage = await service.ListPageAsync(admin.Id, true, new() { PageSize = 1 });
            Assert.Single(adminPage.Items); Assert.True(adminPage.HasMore); Assert.NotNull(adminPage.Items[0].Evidence);
            Assert.Equal(3, (await service.ListAsync(admin.Id, true)).Count);
        });
    }
    private static AppDbContext Context(string connection) => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseSqlServer(connection, sql => sql.UseNetTopologySuite()).Options, new Scope());
    private static AppUser User() { var email = $"scale-{Guid.NewGuid():N}@ayarla.test";
        return new() { FirstName = "Scale", LastName = "Fixture", Email = email, NormalizedEmail = email.ToUpperInvariant(), PasswordHash = "test-only" }; }
    private static Business Business(Tenant tenant, AppUser owner, string name, string zone) => new()
    { TenantId = tenant.Id, OwnerId = owner.Id, Name = name, Category = "Kuaför", CategoryId = "hair", City = "İstanbul", District = "Kadıköy",
        VerificationStatus = BusinessVerificationStatus.Verified, TimeZoneId = zone, Location = new Point(29, 41) { SRID = 4326 } };
    private static DayOfWeek Previous(DayOfWeek day) => day == DayOfWeek.Sunday ? DayOfWeek.Saturday : day - 1;
    private sealed class Scope : ITenantService { public Guid? GetTenantId() => null; }
    private sealed class Clock(DateTimeOffset at) : TimeProvider { public override DateTimeOffset GetUtcNow() => at; }
    private sealed record Scenario(string Zone, string At, bool Expected, string Kind);
}

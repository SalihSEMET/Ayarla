using Ayarla.Application.DTOs.Discovery;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.Infrastructure.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace Ayarla.Infrastructure.Tests.Marketplace;

// Deferred specification; no test database is created during development.
public sealed class SqlServerMarketplaceExperienceTests
{
    [SqlServerFact]
    public async Task ProfileEditsCollectionsAndWaitlistsRespectWorkspaceAndCustomerOwnership()
    {
        var server = Environment.GetEnvironmentVariable("AYARLA_TEST_SQLSERVER") ?? throw new InvalidOperationException("Test server required.");
        var database = $"Ayarla_Marketplace9_{Guid.NewGuid():N}";
        var connection = new SqlConnectionStringBuilder(server) { InitialCatalog = database }.ConnectionString;
        var tenant = Tenant.Create("Market", $"market-{Guid.NewGuid():N}");
        var otherTenant = Tenant.Create("Other", $"other-{Guid.NewGuid():N}");
        var owner = User("owner@marketplace.test"); var staff = User("staff@marketplace.test"); var customer = User("customer@marketplace.test"); var other = User("other@marketplace.test");
        var business = new Business { Name = "Kuaför Market", CategoryId = "hair", Category = "Kuaför", TenantId = tenant.Id, OwnerId = owner.Id,
            VerificationStatus = BusinessVerificationStatus.Verified, TimeZoneId = "UTC", Location = new Point(29, 41) { SRID = 4326 } };
        var employee = Employee.Create(tenant.Id, staff.Id, "Stylist");
        var service = Ayarla.Domain.Entities.Tenant.EmployeeService.CreateApproved(tenant.Id, employee.Id, "Haircut", 30, 10, 100);
        try
        {
            await using (var db = Context(connection, null))
            {
                await db.Database.MigrateAsync();
                db.AddRange(tenant, otherTenant, owner, staff, customer, other, business, employee, service,
                    UserRoleAssignment.Create(owner.Id, UserRole.BusinessOwner, tenant.Id), UserRoleAssignment.Create(staff.Id, UserRole.Employee, tenant.Id),
                    UserRoleAssignment.Create(customer.Id, UserRole.Customer), UserRoleAssignment.Create(other.Id, UserRole.Customer));
                await db.SaveChangesAsync();
            }
            await using (var db = Context(connection, otherTenant.Id))
                await Assert.ThrowsAsync<ForbiddenException>(() => Manager(db).GetProfileAsync(owner.Id, default));
            await using (var db = Context(connection, tenant.Id))
            {
                var manager = Manager(db);
                await manager.UpdateProfileAsync(owner.Id, new("hair", "Our salon", "+90 555 000 0000", "https://example.com", null, ["wifi"]), default);
                await manager.UpdateBiographyAsync(owner.Id, employee.Id, new("Stylist biography"), default);
                await manager.UpdateServiceDescriptionAsync(owner.Id, service.Id, new("Haircut description"), default);
                await Assert.ThrowsAsync<ForbiddenException>(() => manager.UpdateBiographyAsync(staff.Id, employee.Id, new("Not owner"), default));
                Assert.Equal("Stylist biography", Assert.Single((await manager.GetProfileAsync(owner.Id, default)).Employees).Biography);
            }
            await using (var db = Context(connection, null))
            {
                var manager = Manager(db);
                var detail = await new DiscoveryManager(db, new Clock()).GetBusinessDetailAsync(business.Id);
                Assert.Equal("Our salon", detail.Description);
                Assert.Equal("Haircut description", Assert.Single(Assert.Single(detail.Employees).Services).Description);
                await manager.BookmarkAsync(customer.Id, business.Id, true, default);
                await manager.BookmarkAsync(customer.Id, business.Id, null, default);
                await manager.SaveSearchAsync(customer.Id, new("Near me", new() { City = "City", Latitude = 41, Longitude = 29, Sort = BusinessSortOption.Distance }), default);
                var mine = await manager.GetLibraryAsync(customer.Id, default);
                Assert.Single(mine.Favorites); Assert.Single(mine.Recent);
                Assert.Null(Assert.Single(mine.Searches).Filters.Latitude);
                Assert.Equal(BusinessSortOption.Recommended, Assert.Single(mine.Searches).Filters.Sort);
                var date = new DateOnly(2030, 1, 2);
                var wait = await manager.JoinWaitlistAsync(customer.Id, new(business.Id, employee.Id, service.Id, date), default);
                Assert.Equal(wait, await manager.JoinWaitlistAsync(customer.Id, new(business.Id, employee.Id, service.Id, date), default));
                var theirs = await manager.GetLibraryAsync(other.Id, default);
                Assert.Empty(theirs.Favorites); Assert.Empty(theirs.Recent); Assert.Empty(theirs.Searches); Assert.Empty(theirs.Waitlist);
                await manager.CancelWaitlistAsync(other.Id, wait, default);
                Assert.Single((await manager.GetLibraryAsync(customer.Id, default)).Waitlist);
                await manager.CancelWaitlistAsync(customer.Id, wait, default);
                Assert.Empty((await manager.GetLibraryAsync(customer.Id, default)).Waitlist);
                await db.Tenants.Where(x => x.Id == tenant.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, false));
                Assert.Empty((await manager.GetLibraryAsync(customer.Id, default)).Favorites);
                await Assert.ThrowsAsync<ResourceNotFoundException>(() => new AppointmentManager(db, new Clock(), new AppointmentLifecycleOptions())
                    .GetAvailableTimeSlotsAsync(business.Id, employee.Id, service.Id, date));
            }
        }
        finally
        {
            if (new SqlConnectionStringBuilder(connection).InitialCatalog != database || !database.StartsWith("Ayarla_Marketplace9_", StringComparison.Ordinal))
                throw new InvalidOperationException("Refusing cleanup of an unexpected database.");
            await using var cleanup = Context(connection, null); await cleanup.Database.EnsureDeletedAsync();
        }
    }
    private static AppUser User(string email) => new() { FirstName = "Market", LastName = "Tester", Email = email, NormalizedEmail = email.ToUpperInvariant(), PasswordHash = "test-only" };
    private static MarketplaceManager Manager(AppDbContext db) => new(db, new Clock(), new AppointmentManager(db, new Clock(), new AppointmentLifecycleOptions()));
    private static AppDbContext Context(string connection, Guid? tenant) => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection, sql => sql.UseNetTopologySuite()).Options, new Scope(tenant));
    private sealed class Scope(Guid? tenant) : ITenantService { public Guid? GetTenantId() => tenant; }
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero); }
}

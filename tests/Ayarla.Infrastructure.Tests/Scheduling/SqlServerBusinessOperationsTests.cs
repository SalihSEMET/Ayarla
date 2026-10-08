using Ayarla.Application.DTOs.Appointment;
using Ayarla.Application.DTOs.Business;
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
using EmployeeService = Ayarla.Domain.Entities.Tenant.EmployeeService;

namespace Ayarla.Infrastructure.Tests.Scheduling;

// Deferred: writing this specification does not provision or run a test database.
public sealed class SqlServerBusinessOperationsTests
{
    private static readonly DateTimeOffset Now = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);
    [SqlServerFact]
    public async Task Permissions_templates_exceptions_and_moves_preserve_tenant_and_booking_boundaries()
    {
        var server = Environment.GetEnvironmentVariable("AYARLA_TEST_SQLSERVER") ?? throw new InvalidOperationException("SQL test configuration is missing.");
        var connection = new SqlConnectionStringBuilder(server) { InitialCatalog = $"Ayarla_BusinessOperations_{Guid.NewGuid():N}" }.ConnectionString;
        try
        {
            var tenant = Tenant.Create("Operations", $"operations-{Guid.NewGuid():N}");
            var otherTenant = Tenant.Create("Other", $"other-{Guid.NewGuid():N}");
            var owner = User("owner@operations.test"); var employeeUser = User("employee@operations.test"); var customer = User("customer@operations.test");
            var employee = Employee.Create(tenant.Id, employeeUser.Id, "Reception");
            var service = EmployeeService.CreateApproved(tenant.Id, employee.Id, "Service", 30, 15, 100m);
            var business = new Business { TenantId = tenant.Id, OwnerId = owner.Id, Name = "Operations", Category = "Education",
                VerificationStatus = BusinessVerificationStatus.Verified, TimeZoneId = "UTC", Location = new Point(29, 41) { SRID = 4326 } };
            await using (var seed = Context(connection, null))
            {
                await seed.Database.MigrateAsync();
                seed.AddRange(tenant, otherTenant, owner, employeeUser, customer, employee, service, business,
                    UserRoleAssignment.Create(owner.Id, UserRole.BusinessOwner, tenant.Id),
                    UserRoleAssignment.Create(employeeUser.Id, UserRole.Employee, tenant.Id),
                    UserRoleAssignment.Create(customer.Id, UserRole.Customer),
                    BusinessOpeningHour.CreateOpen(business.Id, DayOfWeek.Wednesday, new TimeOnly(9, 0), new TimeOnly(18, 0)));
                await seed.SaveChangesAsync();
            }
            await using (var ownerDb = Context(connection, tenant.Id))
            {
                var operations = new BusinessOperationsManager(ownerDb, new Clock());
                var template = await operations.SaveTemplateAsync(owner.Id, new(employee.Id, "Week", [new(3, new(9, 0), new(18, 0))]), default);
                await operations.ApplyTemplateAsync(owner.Id, new(template, new(2030, 1, 2), new(2030, 1, 2)), default);
                await operations.SetPermissionsAsync(owner.Id, employee.Id, new(BusinessPermission.ViewFinance), default);
            }
            await using (var financeDb = Context(connection, tenant.Id))
            {
                var operations = new BusinessOperationsManager(financeDb, new Clock());
                Assert.Equal(0, (await operations.GetFinanceAsync(employeeUser.Id, new(2030, 1, 1), new(2030, 1, 2), default)).CompletedCount);
                await Assert.ThrowsAsync<ForbiddenException>(() => Manager(financeDb).GetCalendarAsync(employeeUser.Id, new(2030, 1, 2), new(2030, 1, 2), null, null, default));
                await Assert.ThrowsAsync<ForbiddenException>(() => operations.SetPermissionsAsync(employeeUser.Id, employee.Id, new(BusinessPermission.All), default));
            }
            await using (var otherDb = Context(connection, otherTenant.Id))
            {
                Assert.Empty(await otherDb.WeeklyScheduleTemplates.ToListAsync());
                await Assert.ThrowsAsync<ForbiddenException>(() => new BusinessOperationsManager(otherDb, new Clock()).GetAccessAsync(owner.Id, default));
            }
            Guid appointmentId;
            await using (var bookingDb = Context(connection, null))
                appointmentId = await Manager(bookingDb).CreateAppointmentAsync(customer.Id, new() { BookingRequestId = Guid.NewGuid(),
                    BusinessId = business.Id, EmployeeId = employee.Id, EmployeeServiceId = service.Id, StartAt = Now.AddDays(1).AddHours(10) });
            await using (var ownerDb = Context(connection, tenant.Id))
            {
                var operations = new BusinessOperationsManager(ownerDb, new Clock());
                await Assert.ThrowsAsync<ConflictException>(() => operations.ReplaceSchedulesAsync(owner.Id, new(employee.Id, new(2030, 1, 2), new(2030, 1, 2), []), default));
                await operations.AddExceptionAsync(owner.Id, new(employee.Id, AvailabilityExceptionKind.Break, Now.AddDays(1).AddHours(12), Now.AddDays(1).AddHours(13), "Lunch break"), default);
                await operations.SetPermissionsAsync(owner.Id, employee.Id, new(BusinessPermission.ViewCalendar | BusinessPermission.ManageCalendar), default);
                await Manager(ownerDb).RescheduleAsync(owner.Id, appointmentId, false,
                    new(Guid.NewGuid(), Now.AddDays(1).AddHours(11), Convert.ToBase64String((await ownerDb.Appointments.SingleAsync()).RowVersion), "Schedule changed"), default);
            }
            var requestId = Guid.NewGuid(); RescheduleAppointmentDto request;
            await using (var customerDb = Context(connection, null))
            {
                var manager = Manager(customerDb);
                var slots = await manager.GetRescheduleSlotsAsync(customer.Id, appointmentId, true, new(2030, 1, 2), default);
                Assert.DoesNotContain(slots, x => x.StartAtUtc >= Now.AddDays(1).AddHours(12) && x.StartAtUtc < Now.AddDays(1).AddHours(13));
                var appointment = await customerDb.Appointments.IgnoreQueryFilters().SingleAsync(x => x.Id == appointmentId);
                request = new(requestId, Now.AddDays(1).AddHours(14), Convert.ToBase64String(appointment.RowVersion), "Customer plans changed");
                await manager.RescheduleAsync(customer.Id, appointmentId, true, request, default);
                await manager.RescheduleAsync(customer.Id, appointmentId, true, request, default);
                Assert.Equal(1, await customerDb.AppointmentMoves.IgnoreQueryFilters().CountAsync(x => x.RequestId == requestId));
                await Assert.ThrowsAsync<ConflictException>(() => manager.RescheduleAsync(customer.Id, appointmentId, true, request with { StartAt = Now.AddDays(1).AddHours(15) }, default));
            }
            await using (var ownerDb = Context(connection, tenant.Id))
                await new BusinessOperationsManager(ownerDb, new Clock()).SetPermissionsAsync(owner.Id, employee.Id, new(BusinessPermission.None), default);
            await using (var revokedDb = Context(connection, tenant.Id))
                await Assert.ThrowsAsync<ForbiddenException>(() => Manager(revokedDb).GetCalendarAsync(employeeUser.Id, new(2030, 1, 2), new(2030, 1, 2), null, null, default));
        }
        finally
        {
            await using var cleanup = Context(connection, null);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }
    private static AppUser User(string email) => new() { FirstName = "Operations", LastName = "Tester", Email = email, NormalizedEmail = email.ToUpperInvariant(), PasswordHash = "test-only" };
    private static AppointmentManager Manager(AppDbContext db) => new(db, new Clock(), new AppointmentLifecycleOptions());
    private static AppDbContext Context(string connection, Guid? tenant) => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseSqlServer(connection, sql => sql.UseNetTopologySuite()).Options, new Scope(tenant));
    private sealed class Scope(Guid? tenant) : ITenantService { public Guid? GetTenantId() => tenant; }
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => Now; }
}

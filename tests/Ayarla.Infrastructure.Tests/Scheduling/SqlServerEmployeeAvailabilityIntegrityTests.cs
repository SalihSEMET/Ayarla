using Ayarla.Application.DTOs.EmployeeSchedule;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.Infrastructure.Services;
using Ayarla.Infrastructure.Tests;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using EmployeeManager = Ayarla.Infrastructure.Services.EmployeeService;
using EmployeeServiceEntity = Ayarla.Domain.Entities.Tenant.EmployeeService;

namespace Ayarla.Infrastructure.Tests.Scheduling;

public sealed class SqlServerEmployeeAvailabilityIntegrityTests
{
    private const string ConnectionStringVariable = "AYARLA_TEST_SQLSERVER";
    private static readonly DateTimeOffset Now =
        new(2030, 1, 1, 9, 0, 0, TimeSpan.Zero);

    [SqlServerFact]
    public async Task Concurrent_schedule_writes_are_serialized_and_deleted_starts_are_reusable()
    {
        var serverConnectionString = GetServerConnectionString();
        var databaseConnectionString = CreateIsolatedDatabaseConnectionString(
            serverConnectionString);

        try
        {
            var scenario = await InitializeEmployeeScenarioAsync(databaseConnectionString);
            var releaseAttempts = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously);
            var firstAttempt = TryAddScheduleAsync(
                databaseConnectionString,
                scenario,
                new TimeOnly(9, 0),
                new TimeOnly(12, 0),
                releaseAttempts.Task);
            var secondAttempt = TryAddScheduleAsync(
                databaseConnectionString,
                scenario,
                new TimeOnly(10, 0),
                new TimeOnly(13, 0),
                releaseAttempts.Task);

            releaseAttempts.SetResult();
            var results = await Task.WhenAll(firstAttempt, secondAttempt);

            var successful = Assert.Single(results, result => result.Exception is null);
            Assert.IsType<ConflictException>(
                Assert.Single(results, result => result.Exception is not null).Exception);

            await using (var deleteContext = CreateContext(
                             databaseConnectionString,
                             scenario.TenantId))
            {
                var manager = new EmployeeScheduleManager(
                    deleteContext,
                    new FixedTimeProvider(Now));
                await manager.DeleteScheduleAsync(successful.ScheduleId!.Value);

                await manager.AddScheduleAsync(new CreateEmployeeScheduleDto
                {
                    EmployeeId = scenario.EmployeeId,
                    WorkDate = scenario.WorkDate,
                    StartsAt = successful.StartsAt,
                    EndsAt = successful.EndsAt,
                    Notes = "Replacement"
                });
            }

            await using var verification = CreateContext(databaseConnectionString, null);
            var schedules = await verification.EmployeeSchedules
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(schedule =>
                    schedule.TenantId == scenario.TenantId &&
                    schedule.EmployeeId == scenario.EmployeeId)
                .ToListAsync();
            Assert.Equal(2, schedules.Count);
            Assert.Single(schedules, schedule => schedule.IsActive);
            Assert.Single(schedules, schedule => !schedule.IsActive);
        }
        finally
        {
            await DeleteDatabaseAsync(databaseConnectionString);
        }
    }

    [SqlServerFact]
    public async Task Active_lifecycle_appointment_blocks_employee_and_service_deactivation()
    {
        var serverConnectionString = GetServerConnectionString();
        var databaseConnectionString = CreateIsolatedDatabaseConnectionString(
            serverConnectionString);

        try
        {
            var scenario = await InitializeAppointmentScenarioAsync(databaseConnectionString);

            await using (var serviceContext = CreateContext(
                             databaseConnectionString,
                             scenario.TenantId))
            {
                var manager = new EmployeeServiceManager(
                    serviceContext,
                    new FixedTimeProvider(Now));
                await Assert.ThrowsAsync<ConflictException>(() =>
                    manager.DeleteServiceAsync(scenario.ServiceId));
            }

            await using (var employeeContext = CreateContext(
                             databaseConnectionString,
                             scenario.TenantId))
            {
                var manager = new EmployeeManager(
                    employeeContext,
                    new FixedTimeProvider(Now));
                await Assert.ThrowsAsync<ConflictException>(() =>
                    manager.DeleteEmployeeAsync(scenario.EmployeeId));
            }

            await AssertDeactivationStateAsync(
                databaseConnectionString,
                scenario,
                expectedActive: true);

            await using (var cancellationContext = CreateContext(
                             databaseConnectionString,
                             scenario.TenantId))
            {
                var appointment = await cancellationContext.Appointments
                    .SingleAsync(item => item.Id == scenario.AppointmentId);
                var history = appointment.TransitionTo(
                    AppointmentLifecycleAction.Cancel,
                    AppointmentActorType.Customer,
                    scenario.CustomerId,
                    AppointmentStatusReason.CanceledByCustomer,
                    "Customer plans changed.",
                    Now.UtcDateTime.AddMinutes(1));
                cancellationContext.AppointmentStatusHistories.Add(history);
                await cancellationContext.SaveChangesAsync();
            }

            await using (var serviceContext = CreateContext(
                             databaseConnectionString,
                             scenario.TenantId))
            {
                await new EmployeeServiceManager(
                        serviceContext,
                        new FixedTimeProvider(Now))
                    .DeleteServiceAsync(scenario.ServiceId);
            }

            await using (var employeeContext = CreateContext(
                             databaseConnectionString,
                             scenario.TenantId))
            {
                await new EmployeeManager(
                        employeeContext,
                        new FixedTimeProvider(Now))
                    .DeleteEmployeeAsync(scenario.EmployeeId);
            }

            await AssertDeactivationStateAsync(
                databaseConnectionString,
                scenario,
                expectedActive: false);
        }
        finally
        {
            await DeleteDatabaseAsync(databaseConnectionString);
        }
    }

    [SqlServerFact]
    public async Task Started_appointment_remains_protected_after_its_reserved_window()
    {
        var serverConnectionString = GetServerConnectionString();
        foreach (var lifecycleStatus in new[]
                 {
                     AppointmentStatus.CheckedIn,
                     AppointmentStatus.InProgress
                 })
        {
            var databaseConnectionString = CreateIsolatedDatabaseConnectionString(
                serverConnectionString);

            try
            {
                var scenario = await InitializeAppointmentScenarioAsync(
                    databaseConnectionString,
                    pastLifecycleStatus: lifecycleStatus);

                await using (var serviceContext = CreateContext(
                                 databaseConnectionString,
                                 scenario.TenantId))
                {
                    await Assert.ThrowsAsync<ConflictException>(() =>
                        new EmployeeServiceManager(
                                serviceContext,
                                new FixedTimeProvider(Now))
                            .DeleteServiceAsync(scenario.ServiceId));
                }

                await using (var employeeContext = CreateContext(
                                 databaseConnectionString,
                                 scenario.TenantId))
                {
                    await Assert.ThrowsAsync<ConflictException>(() =>
                        new EmployeeManager(
                                employeeContext,
                                new FixedTimeProvider(Now))
                            .DeleteEmployeeAsync(scenario.EmployeeId));
                }

                await AssertDeactivationStateAsync(
                    databaseConnectionString,
                    scenario,
                    expectedActive: true);

                await using var verification = CreateContext(databaseConnectionString, null);
                var appointment = await verification.Appointments
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .SingleAsync(item => item.Id == scenario.AppointmentId);
                Assert.Equal(lifecycleStatus, appointment.Status);
                Assert.True(appointment.ReservedUntilUtc <= Now.UtcDateTime);
            }
            finally
            {
                await DeleteDatabaseAsync(databaseConnectionString);
            }
        }
    }

    [SqlServerFact]
    public async Task Unstarted_appointment_no_longer_blocks_deactivation_after_reserved_window()
    {
        var serverConnectionString = GetServerConnectionString();
        foreach (var lifecycleStatus in new[]
                 {
                     AppointmentStatus.Pending,
                     AppointmentStatus.Approved
                 })
        {
            var databaseConnectionString = CreateIsolatedDatabaseConnectionString(
                serverConnectionString);

            try
            {
                var scenario = await InitializeAppointmentScenarioAsync(
                    databaseConnectionString,
                    pastLifecycleStatus: lifecycleStatus);

                await using (var serviceContext = CreateContext(
                                 databaseConnectionString,
                                 scenario.TenantId))
                {
                    await new EmployeeServiceManager(
                            serviceContext,
                            new FixedTimeProvider(Now))
                        .DeleteServiceAsync(scenario.ServiceId);
                }

                await using (var employeeContext = CreateContext(
                                 databaseConnectionString,
                                 scenario.TenantId))
                {
                    await new EmployeeManager(
                            employeeContext,
                            new FixedTimeProvider(Now))
                        .DeleteEmployeeAsync(scenario.EmployeeId);
                }

                await AssertDeactivationStateAsync(
                    databaseConnectionString,
                    scenario,
                    expectedActive: false);
            }
            finally
            {
                await DeleteDatabaseAsync(databaseConnectionString);
            }
        }
    }

    private static async Task<EmployeeScenario> InitializeEmployeeScenarioAsync(
        string connectionString)
    {
        await using var context = CreateContext(connectionString, null);
        await context.Database.MigrateAsync();

        var tenant = Tenant.Create("Availability Tenant", $"availability-{Guid.NewGuid():N}");
        var owner = CreateUser($"owner-{Guid.NewGuid():N}@ayarla.test");
        var employeeUser = CreateUser($"employee-{Guid.NewGuid():N}@ayarla.test");
        var employee = Employee.Create(tenant.Id, employeeUser.Id, "Stylist");
        var business = new Business
        {
            TenantId = tenant.Id, OwnerId = owner.Id, Name = tenant.Name,
            Category = "Berber", CategoryId = "barber", TimeZoneId = "Europe/Istanbul",
            Location = new NetTopologySuite.Geometries.Point(0, 0) { SRID = 4326 }
        };
        context.AddRange(tenant, owner, employeeUser, employee, business,
            UserRoleAssignment.Create(owner.Id, UserRole.BusinessOwner, tenant.Id));
        await context.SaveChangesAsync();

        return new EmployeeScenario(
            tenant.Id,
            employee.Id,
            new DateOnly(2030, 1, 2));
    }

    private static async Task<AppointmentScenario> InitializeAppointmentScenarioAsync(
        string connectionString,
        AppointmentStatus? pastLifecycleStatus = null)
    {
        await using var context = CreateContext(connectionString, null);
        await context.Database.MigrateAsync();

        var tenant = Tenant.Create("Lifecycle Tenant", $"lifecycle-{Guid.NewGuid():N}");
        var employeeUser = CreateUser($"employee-{Guid.NewGuid():N}@ayarla.test");
        var customer = CreateUser($"customer-{Guid.NewGuid():N}@ayarla.test");
        var employee = Employee.Create(tenant.Id, employeeUser.Id, "Barber");
        var employeeRole = UserRoleAssignment.Create(
            employeeUser.Id,
            UserRole.Employee,
            tenant.Id);
        var service = EmployeeServiceEntity.CreateApproved(
            tenant.Id,
            employee.Id,
            "Haircut",
            durationInMinutes: 30,
            bufferInMinutes: 15,
            price: 500m);
        var createdAtUtc = pastLifecycleStatus.HasValue
            ? Now.UtcDateTime.AddDays(-1)
            : Now.UtcDateTime;
        var startAtUtc = pastLifecycleStatus.HasValue
            ? Now.UtcDateTime.AddHours(-2)
            : Now.UtcDateTime.AddDays(1);
        var endAtUtc = startAtUtc.AddMinutes(30);
        var appointment = Appointment.Create(
            tenant.Id,
            customer.Id,
            employee.Id,
            service.Id,
            startAtUtc,
            endAtUtc,
            endAtUtc.AddMinutes(15),
            500m,
            customerNote: null,
            createdAtUtc,
            createdAtUtc.AddHours(12));
        if (pastLifecycleStatus is not null and not AppointmentStatus.Pending)
        {
            appointment.TransitionTo(
                AppointmentLifecycleAction.Approve,
                AppointmentActorType.Employee,
                employeeUser.Id,
                AppointmentStatusReason.Approved,
                reasonNote: null,
                createdAtUtc.AddHours(1));
            if (pastLifecycleStatus is AppointmentStatus.CheckedIn or AppointmentStatus.InProgress)
            {
                appointment.TransitionTo(
                    AppointmentLifecycleAction.CheckIn,
                    AppointmentActorType.Employee,
                    employeeUser.Id,
                    AppointmentStatusReason.CheckedIn,
                    reasonNote: null,
                    startAtUtc);
            }

            if (pastLifecycleStatus == AppointmentStatus.InProgress)
            {
                appointment.TransitionTo(
                    AppointmentLifecycleAction.StartService,
                    AppointmentActorType.Employee,
                    employeeUser.Id,
                    AppointmentStatusReason.ServiceStarted,
                    reasonNote: null,
                    startAtUtc);
            }
        }

        context.AddRange(
            tenant,
            employeeUser,
            customer,
            employee,
            employeeRole,
            service,
            appointment);
        await context.SaveChangesAsync();

        return new AppointmentScenario(
            tenant.Id,
            employeeUser.Id,
            customer.Id,
            employee.Id,
            service.Id,
            appointment.Id);
    }

    private static async Task<ScheduleAttempt> TryAddScheduleAsync(
        string connectionString,
        EmployeeScenario scenario,
        TimeOnly startsAt,
        TimeOnly endsAt,
        Task releaseAttempt)
    {
        await releaseAttempt;
        await using var context = CreateContext(connectionString, scenario.TenantId);
        var manager = new EmployeeScheduleManager(
            context,
            new FixedTimeProvider(Now));
        try
        {
            var scheduleId = await manager.AddScheduleAsync(new CreateEmployeeScheduleDto
            {
                EmployeeId = scenario.EmployeeId,
                WorkDate = scenario.WorkDate,
                StartsAt = startsAt,
                EndsAt = endsAt
            });
            return new ScheduleAttempt(scheduleId, startsAt, endsAt, Exception: null);
        }
        catch (Exception exception)
        {
            return new ScheduleAttempt(ScheduleId: null, startsAt, endsAt, exception);
        }
    }

    private static async Task AssertDeactivationStateAsync(
        string connectionString,
        AppointmentScenario scenario,
        bool expectedActive)
    {
        await using var context = CreateContext(connectionString, null);
        var employee = await context.Employees
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(item => item.Id == scenario.EmployeeId)
            .SingleAsync();
        var service = await context.EmployeeServices
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(item => item.Id == scenario.ServiceId)
            .SingleAsync();
        var role = await context.UserRoleAssignments
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(item =>
                item.UserId == scenario.EmployeeUserId &&
                item.TenantId == scenario.TenantId &&
                item.Role == UserRole.Employee)
            .SingleAsync();

        Assert.Equal(expectedActive, employee.IsActive);
        Assert.Equal(expectedActive, service.IsActive);
        Assert.Equal(expectedActive, role.IsActive);
        Assert.Equal(expectedActive ? 0L : 2L, employee.BookingRevision);
        if (!expectedActive)
        {
            Assert.Equal(Now.UtcDateTime, employee.UpdatedAt);
            Assert.Equal(Now.UtcDateTime, service.UpdatedAt);
            Assert.Equal(Now.UtcDateTime, role.UpdatedAt);
        }
    }

    private static string GetServerConnectionString() =>
        Environment.GetEnvironmentVariable(ConnectionStringVariable)
        ?? throw new InvalidOperationException(
            $"{ConnectionStringVariable} was removed after test discovery.");

    private static string CreateIsolatedDatabaseConnectionString(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString)
        {
            InitialCatalog = $"Ayarla_Availability_{Guid.NewGuid():N}"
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

    private static async Task DeleteDatabaseAsync(string connectionString)
    {
        await using var cleanup = CreateContext(connectionString, null);
        await cleanup.Database.EnsureDeletedAsync();
    }

    private static AppUser CreateUser(string email) => new()
    {
        FirstName = "Test",
        LastName = "User",
        Email = email,
        NormalizedEmail = email.ToUpperInvariant(),
        PasswordHash = "integration-test"
    };

    private sealed record EmployeeScenario(
        Guid TenantId,
        Guid EmployeeId,
        DateOnly WorkDate);

    private sealed record AppointmentScenario(
        Guid TenantId,
        Guid EmployeeUserId,
        Guid CustomerId,
        Guid EmployeeId,
        Guid ServiceId,
        Guid AppointmentId);

    private sealed record ScheduleAttempt(
        Guid? ScheduleId,
        TimeOnly StartsAt,
        TimeOnly EndsAt,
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

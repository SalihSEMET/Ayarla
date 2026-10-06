using System.Data;
using System.Data.Common;
using Ayarla.Application.DTOs.Appointment;
using Ayarla.Application.DTOs.Business;
using Ayarla.Application.DTOs.EmployeeService;
using Ayarla.Application.Interfaces;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.Infrastructure.Services;
using Ayarla.Infrastructure.Tests;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using NetTopologySuite.Geometries;
using EmployeeServiceEntity = Ayarla.Domain.Entities.Tenant.EmployeeService;

namespace Ayarla.Infrastructure.Tests.Scheduling;

public sealed class SqlServerAvailabilityMutationLockingTests
{
    private const string ConnectionStringVariable = "AYARLA_TEST_SQLSERVER";
    private static readonly DateTimeOffset Now =
        new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [SqlServerFact]
    public async Task Opening_hours_replacement_waits_for_inflight_booking_before_committing()
    {
        var databaseConnectionString = CreateIsolatedDatabaseConnectionString(
            GetServerConnectionString());

        try
        {
            var scenario = await InitializeScenarioAsync(databaseConnectionString);
            await using var employeeGateContext = CreateContext(
                databaseConnectionString,
                tenantId: null);
            await employeeGateContext.Database.OpenConnectionAsync();
            var employeeGateSessionId = await GetSessionIdAsync(employeeGateContext);
            await using var employeeGateTransaction =
                await employeeGateContext.Database.BeginTransactionAsync(
                    IsolationLevel.ReadCommitted);
            await employeeGateContext.Employees
                .IgnoreQueryFilters()
                .Where(employee => employee.Id == scenario.EmployeeId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(
                    employee => employee.BookingRevision,
                    employee => employee.BookingRevision + 1));

            await using var bookingContext = CreateContext(
                databaseConnectionString,
                tenantId: null);
            await bookingContext.Database.OpenConnectionAsync();
            var bookingSessionId = await GetSessionIdAsync(bookingContext);
            var bookingManager = CreateAppointmentManager(bookingContext);
            Task<Guid>? bookingTask = null;
            Task? replacementTask = null;
            var employeeGateReleased = false;

            try
            {
                bookingTask = bookingManager.CreateAppointmentAsync(
                    scenario.CustomerId,
                    CreateBookingRequest(scenario));
                await WaitUntilBlockedByAsync(
                    databaseConnectionString,
                    bookingSessionId,
                    employeeGateSessionId,
                    bookingTask);

                await using var profileContext = CreateContext(
                    databaseConnectionString,
                    scenario.TenantId);
                await profileContext.Database.OpenConnectionAsync();
                var profileSessionId = await GetSessionIdAsync(profileContext);
                var profileManager = new BusinessProfileManager(
                    profileContext,
                    new FixedTimeProvider(Now));

                replacementTask = profileManager.ReplaceOpeningHoursAsync(CreateClosedWeek());
                await WaitUntilBlockedByAsync(
                    databaseConnectionString,
                    profileSessionId,
                    bookingSessionId,
                    replacementTask);

                Assert.False(replacementTask.IsCompleted);
                await employeeGateTransaction.CommitAsync();
                employeeGateReleased = true;

                var appointmentId = await bookingTask.WaitAsync(TimeSpan.FromSeconds(15));
                await replacementTask.WaitAsync(TimeSpan.FromSeconds(15));

                await using var verification = CreateContext(
                    databaseConnectionString,
                    tenantId: null);
                Assert.True(await verification.Appointments
                    .IgnoreQueryFilters()
                    .AnyAsync(appointment => appointment.Id == appointmentId));
                var openingHours = await verification.BusinessOpeningHours
                    .IgnoreQueryFilters()
                    .Where(hours => hours.BusinessId == scenario.BusinessId)
                    .ToListAsync();
                Assert.Equal(7, openingHours.Count);
                Assert.All(openingHours, hours => Assert.True(hours.IsClosed));
            }
            finally
            {
                if (!employeeGateReleased)
                {
                    await employeeGateTransaction.RollbackAsync();
                }

                await ObserveAsync(bookingTask);
                await ObserveAsync(replacementTask);
            }
        }
        finally
        {
            await DeleteDatabaseAsync(databaseConnectionString);
        }
    }

    [SqlServerFact]
    public async Task Service_rejection_waits_for_booking_that_already_read_the_service()
    {
        var databaseConnectionString = CreateIsolatedDatabaseConnectionString(
            GetServerConnectionString());

        try
        {
            var scenario = await InitializeScenarioAsync(databaseConnectionString);
            var scheduleReadGate = new ScheduleReadGateInterceptor();

            await using var bookingContext = CreateContext(
                databaseConnectionString,
                tenantId: null,
                scheduleReadGate);
            await bookingContext.Database.OpenConnectionAsync();
            var bookingSessionId = await GetSessionIdAsync(bookingContext);
            var bookingManager = CreateAppointmentManager(bookingContext);
            Task<Guid>? bookingTask = null;
            Task? rejectionTask = null;

            try
            {
                bookingTask = bookingManager.CreateAppointmentAsync(
                    scenario.CustomerId,
                    CreateBookingRequest(scenario));
                await scheduleReadGate.WaitUntilReachedAsync();

                await using var rejectionContext = CreateContext(
                    databaseConnectionString,
                    scenario.TenantId);
                await rejectionContext.Database.OpenConnectionAsync();
                var rejectionSessionId = await GetSessionIdAsync(rejectionContext);
                var serviceManager = new EmployeeServiceManager(
                    rejectionContext,
                    new FixedTimeProvider(Now));

                rejectionTask = serviceManager.RejectServiceAsync(
                    scenario.ServiceId,
                    new RejectEmployeeServiceDto
                    {
                        Reason = "Service is no longer offered."
                    });
                await WaitUntilBlockedByAsync(
                    databaseConnectionString,
                    rejectionSessionId,
                    bookingSessionId,
                    rejectionTask);

                Assert.False(rejectionTask.IsCompleted);
                scheduleReadGate.Release();

                var appointmentId = await bookingTask.WaitAsync(TimeSpan.FromSeconds(15));
                await rejectionTask.WaitAsync(TimeSpan.FromSeconds(15));

                await using var verification = CreateContext(
                    databaseConnectionString,
                    tenantId: null);
                var appointment = await verification.Appointments
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .SingleAsync(item => item.Id == appointmentId);
                var service = await verification.EmployeeServices
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .SingleAsync(item => item.Id == scenario.ServiceId);
                Assert.Equal(scenario.ServiceId, appointment.EmployeeServiceId);
                Assert.Equal(ServiceApprovalStatus.Rejected, service.ApprovalStatus);
                Assert.Equal("Service is no longer offered.", service.RejectionReason);
            }
            finally
            {
                scheduleReadGate.Release();
                await ObserveAsync(bookingTask);
                await ObserveAsync(rejectionTask);
            }
        }
        finally
        {
            await DeleteDatabaseAsync(databaseConnectionString);
        }
    }

    private static async Task<AvailabilityScenario> InitializeScenarioAsync(
        string connectionString)
    {
        await using var context = CreateContext(connectionString, tenantId: null);
        await context.Database.MigrateAsync();

        var tenant = Tenant.Create(
            "Availability Mutation Tenant",
            $"availability-mutation-{Guid.NewGuid():N}");
        var owner = CreateUser($"owner-{Guid.NewGuid():N}@ayarla.test");
        var employeeUser = CreateUser($"employee-{Guid.NewGuid():N}@ayarla.test");
        var customer = CreateUser($"customer-{Guid.NewGuid():N}@ayarla.test");
        var business = new Business
        {
            TenantId = tenant.Id,
            OwnerId = owner.Id,
            VerificationStatus = Ayarla.Domain.Enums.BusinessVerificationStatus.Verified,
            Name = "Availability Mutation Business",
            Category = "Barber",
            Location = new Point(29.03, 40.99) { SRID = 4326 },
            City = "Istanbul",
            District = "Kadikoy",
            Neighborhood = "Caferaga",
            Street = "Test Street",
            AddressDetail = "1",
            TimeZoneId = "Europe/Istanbul"
        };
        var employee = Employee.Create(tenant.Id, employeeUser.Id, "Barber");
        var service = EmployeeServiceEntity.CreateApproved(
            tenant.Id,
            employee.Id,
            "Haircut",
            durationInMinutes: 30,
            bufferInMinutes: 15,
            price: 500m);
        var schedule = EmployeeSchedule.Create(
            tenant.Id,
            employee.Id,
            new DateOnly(2030, 1, 2),
            new TimeOnly(10, 0),
            new TimeOnly(12, 0));
        var openingHours = BusinessOpeningHour.CreateOpen(
            business.Id,
            DayOfWeek.Wednesday,
            new TimeOnly(9, 0),
            new TimeOnly(13, 0));

        context.AddRange(
            tenant,
            owner,
            employeeUser,
            customer,
            business,
            employee,
            service,
            schedule,
            openingHours);
        await context.SaveChangesAsync();

        return new AvailabilityScenario(
            tenant.Id,
            business.Id,
            employee.Id,
            service.Id,
            customer.Id);
    }

    private static AppointmentManager CreateAppointmentManager(AppDbContext context) => new(
        context,
        new FixedTimeProvider(Now),
        new AppointmentLifecycleOptions());

    private static CreateAppointmentDto CreateBookingRequest(
        AvailabilityScenario scenario) => new()
    {
        BookingRequestId = Guid.CreateVersion7(),
        BusinessId = scenario.BusinessId,
        EmployeeId = scenario.EmployeeId,
        EmployeeServiceId = scenario.ServiceId,
        StartAt = new DateTimeOffset(2030, 1, 2, 7, 0, 0, TimeSpan.Zero)
    };

    private static UpdateBusinessOpeningHoursDto CreateClosedWeek() => new()
    {
        Days = Enum.GetValues<DayOfWeek>()
            .Select(day => new BusinessOpeningHourInputDto
            {
                DayOfWeek = day,
                IsClosed = true
            })
            .ToList()
    };

    private static async Task WaitUntilBlockedByAsync(
        string connectionString,
        int blockedSessionId,
        int blockerSessionId,
        Task monitoredTask)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        var deadline = DateTime.UtcNow.AddSeconds(10);
        int? lastObservedBlocker = null;

        while (DateTime.UtcNow < deadline)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT [blocking_session_id]
                FROM sys.dm_exec_requests
                WHERE [session_id] = @sessionId;
                """;
            command.Parameters.AddWithValue("@sessionId", blockedSessionId);
            var result = await command.ExecuteScalarAsync();
            lastObservedBlocker = result is null or DBNull
                ? null
                : Convert.ToInt32(result);
            if (lastObservedBlocker == blockerSessionId)
            {
                return;
            }

            if (monitoredTask.IsCompleted)
            {
                await monitoredTask;
                throw new InvalidOperationException(
                    $"SQL session {blockedSessionId} completed before it was blocked by " +
                    $"session {blockerSessionId}.");
            }

            await Task.Delay(25);
        }

        throw new TimeoutException(
            $"SQL session {blockedSessionId} was not blocked by session " +
            $"{blockerSessionId}; last observed blocker was " +
            $"{lastObservedBlocker?.ToString() ?? "none"}.");
    }

    private static async Task<int> GetSessionIdAsync(AppDbContext context)
    {
        var connection = (SqlConnection)context.Database.GetDbConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT @@SPID;";
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static async Task ObserveAsync(Task? task)
    {
        if (task is null)
        {
            return;
        }

        try
        {
            await task.WaitAsync(TimeSpan.FromSeconds(15));
        }
        catch
        {
            // Preserve the original assertion or timeout from the test body.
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
            InitialCatalog = $"Ayarla_AvailabilityMutation_{Guid.NewGuid():N}"
        };
        return builder.ConnectionString;
    }

    private static AppDbContext CreateContext(
        string connectionString,
        Guid? tenantId,
        IInterceptor? interceptor = null)
    {
        var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(
                connectionString,
                sqlServer =>
                {
                    sqlServer.UseNetTopologySuite();
                    sqlServer.CommandTimeout(20);
                });
        if (interceptor is not null)
        {
            optionsBuilder.AddInterceptors(interceptor);
        }

        return new AppDbContext(optionsBuilder.Options, new TestTenantService(tenantId));
    }

    private static async Task DeleteDatabaseAsync(string connectionString)
    {
        await using var cleanup = CreateContext(connectionString, tenantId: null);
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

    private sealed record AvailabilityScenario(
        Guid TenantId,
        Guid BusinessId,
        Guid EmployeeId,
        Guid ServiceId,
        Guid CustomerId);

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

    private sealed class ScheduleReadGateInterceptor : DbCommandInterceptor
    {
        private readonly TaskCompletionSource _reached = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private int _entered;

        public Task WaitUntilReachedAsync() =>
            _reached.Task.WaitAsync(TimeSpan.FromSeconds(10));

        public void Release() => _release.TrySetResult();

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains(
                    "[ops].[EmployeeSchedules]",
                    StringComparison.Ordinal) &&
                Interlocked.CompareExchange(ref _entered, 1, 0) == 0)
            {
                _reached.TrySetResult();
                await _release.Task.WaitAsync(
                    TimeSpan.FromSeconds(15),
                    cancellationToken);
            }

            return result;
        }
    }
}

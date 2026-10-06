using Ayarla.Application.DTOs.Appointment;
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
using EmployeeServiceEntity = Ayarla.Domain.Entities.Tenant.EmployeeService;

namespace Ayarla.Infrastructure.Tests.Scheduling;

public sealed class SqlServerBookingIdempotencyIntegrationTests
{
    private const string ConnectionStringVariable = "AYARLA_TEST_SQLSERVER";
    private static readonly DateTimeOffset Now = new(
        2030,
        1,
        1,
        0,
        0,
        0,
        TimeSpan.Zero);

    [SqlServerFact]
    public async Task Booking_is_idempotent_customer_safe_and_bounded_by_business_hours()
    {
        var serverConnectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable)
            ?? throw new InvalidOperationException(
                $"{ConnectionStringVariable} was removed after test discovery.");
        var connectionString = CreateIsolatedDatabaseConnectionString(serverConnectionString);

        try
        {
            var scenario = await InitializeScenarioAsync(connectionString);

            await AssertBusinessHoursBoundariesAsync(connectionString, scenario);
            await AssertReplayAndPayloadConflictAsync(connectionString, scenario);
            await AssertCrossTenantCustomerOverlapAsync(connectionString, scenario);
            await AssertConcurrentReplayAsync(connectionString, scenario);
        }
        finally
        {
            await using var cleanup = CreateContext(connectionString);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    [SqlServerFact]
    public async Task Concurrent_cross_tenant_overlaps_for_same_customer_allow_only_one_booking()
    {
        var serverConnectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable)
            ?? throw new InvalidOperationException(
                $"{ConnectionStringVariable} was removed after test discovery.");
        var connectionString = CreateIsolatedDatabaseConnectionString(serverConnectionString);

        try
        {
            var scenario = await InitializeScenarioAsync(connectionString);
            var firstRequest = CreateRequest(
                Guid.CreateVersion7(),
                scenario.FirstBusinessId,
                scenario.FirstEmployeeId,
                scenario.FirstServiceId,
                At(2030, 1, 2, 9, 0));
            var secondRequest = CreateRequest(
                Guid.CreateVersion7(),
                scenario.SecondBusinessId,
                scenario.SecondEmployeeId,
                scenario.SecondServiceId,
                At(2030, 1, 2, 9, 0));
            Assert.NotEqual(firstRequest.BookingRequestId, secondRequest.BookingRequestId);

            await using var firstContext = CreateContext(connectionString);
            await using var secondContext = CreateContext(connectionString);
            var release = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously);
            var firstAttempt = TryBookAfterReleaseAsync(
                CreateManager(firstContext),
                scenario.SecondCustomerId,
                firstRequest,
                release.Task);
            var secondAttempt = TryBookAfterReleaseAsync(
                CreateManager(secondContext),
                scenario.SecondCustomerId,
                secondRequest,
                release.Task);

            release.SetResult();
            var outcomes = await Task.WhenAll(firstAttempt, secondAttempt)
                .WaitAsync(TimeSpan.FromSeconds(15));

            var successful = Assert.Single(outcomes, outcome => outcome.Exception is null);
            Assert.NotNull(successful.AppointmentId);
            var rejected = Assert.Single(outcomes, outcome => outcome.Exception is not null);
            var conflict = Assert.IsType<ConflictException>(rejected.Exception);
            Assert.Contains("overlapping active appointment", conflict.Message);

            await using var verification = CreateContext(connectionString);
            var requestIds = new[]
            {
                firstRequest.BookingRequestId,
                secondRequest.BookingRequestId
            };
            var appointments = await verification.Appointments
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(appointment =>
                    appointment.CustomerId == scenario.SecondCustomerId &&
                    requestIds.Contains(appointment.BookingRequestId!.Value))
                .ToListAsync();
            var appointment = Assert.Single(appointments);
            Assert.Equal(successful.AppointmentId, appointment.Id);
            Assert.Contains(appointment.BookingRequestId!.Value, requestIds);
            Assert.Equal(AppointmentStatus.Pending, appointment.Status);

            var reminders = await verification.AppointmentReminders
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(reminder => reminder.AppointmentId == appointment.Id)
                .ToListAsync();
            Assert.Equal(2, reminders.Count);
            Assert.Single(await verification.AppointmentStatusHistories
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(history => history.AppointmentId == appointment.Id)
                .ToListAsync());
        }
        finally
        {
            await using var cleanup = CreateContext(connectionString);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    private static async Task AssertBusinessHoursBoundariesAsync(
        string connectionString,
        BookingScenario scenario)
    {
        await using var context = CreateContext(connectionString);
        var manager = CreateManager(context);

        var openDaySlots = await manager.GetAvailableTimeSlotsAsync(
            scenario.FirstBusinessId,
            scenario.FirstEmployeeId,
            scenario.FirstServiceId,
            new DateOnly(2030, 1, 2));
        Assert.Contains(openDaySlots, slot => slot.StartAtUtc == At(2030, 1, 2, 9, 0));
        Assert.Contains(openDaySlots, slot => slot.StartAtUtc == At(2030, 1, 2, 9, 15));
        Assert.DoesNotContain(openDaySlots, slot => slot.StartAtUtc < At(2030, 1, 2, 9, 0));
        Assert.DoesNotContain(openDaySlots, slot => slot.StartAtUtc == At(2030, 1, 2, 9, 30));

        Assert.Empty(await manager.GetAvailableTimeSlotsAsync(
            scenario.FirstBusinessId,
            scenario.FirstEmployeeId,
            scenario.FirstServiceId,
            new DateOnly(2030, 1, 3)));

        await Assert.ThrowsAsync<ConflictException>(() => manager.CreateAppointmentAsync(
            scenario.SecondCustomerId,
            CreateRequest(
                Guid.CreateVersion7(),
                scenario.FirstBusinessId,
                scenario.FirstEmployeeId,
                scenario.FirstServiceId,
                At(2030, 1, 2, 8, 45))));
        await Assert.ThrowsAsync<ConflictException>(() => manager.CreateAppointmentAsync(
            scenario.SecondCustomerId,
            CreateRequest(
                Guid.CreateVersion7(),
                scenario.FirstBusinessId,
                scenario.FirstEmployeeId,
                scenario.FirstServiceId,
                At(2030, 1, 2, 9, 30))));
        await Assert.ThrowsAsync<ConflictException>(() => manager.CreateAppointmentAsync(
            scenario.SecondCustomerId,
            CreateRequest(
                Guid.CreateVersion7(),
                scenario.FirstBusinessId,
                scenario.FirstEmployeeId,
                scenario.FirstServiceId,
                At(2030, 1, 3, 9, 0))));
    }

    private static async Task AssertReplayAndPayloadConflictAsync(
        string connectionString,
        BookingScenario scenario)
    {
        var bookingRequestId = Guid.CreateVersion7();
        var request = CreateRequest(
            bookingRequestId,
            scenario.FirstBusinessId,
            scenario.FirstEmployeeId,
            scenario.FirstServiceId,
            At(2030, 1, 2, 9, 0),
            "  Keep this note  ");

        Guid firstAppointmentId;
        await using (var firstContext = CreateContext(connectionString))
        {
            firstAppointmentId = await CreateManager(firstContext).CreateAppointmentAsync(
                scenario.FirstCustomerId,
                request);
        }

        Guid replayedAppointmentId;
        await using (var replayContext = CreateContext(connectionString))
        {
            request.CustomerNote = "Keep this note";
            request.StartAt = request.StartAt.ToOffset(TimeSpan.FromHours(3));
            replayedAppointmentId = await CreateManager(
                    replayContext,
                    At(2030, 1, 3, 12, 0))
                .CreateAppointmentAsync(scenario.FirstCustomerId, request);
        }

        Assert.Equal(firstAppointmentId, replayedAppointmentId);
        await using (var mismatchContext = CreateContext(connectionString))
        {
            var mismatch = CreateRequest(
                bookingRequestId,
                scenario.FirstBusinessId,
                scenario.FirstEmployeeId,
                scenario.FirstServiceId,
                At(2030, 1, 2, 9, 15),
                "Keep this note");
            await Assert.ThrowsAsync<ConflictException>(() =>
                CreateManager(mismatchContext).CreateAppointmentAsync(
                    scenario.FirstCustomerId,
                    mismatch));
        }

        await using var verification = CreateContext(connectionString);
        var appointment = Assert.Single(await verification.Appointments
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(item =>
                item.CustomerId == scenario.FirstCustomerId &&
                item.BookingRequestId == bookingRequestId)
            .ToListAsync());
        Assert.Equal(firstAppointmentId, appointment.Id);
        Assert.Equal("Keep this note", appointment.CustomerNote);
        var reminders = await verification.AppointmentReminders
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(reminder => reminder.AppointmentId == appointment.Id)
            .ToListAsync();
        Assert.Equal(2, reminders.Count);
        Assert.All(reminders, reminder => Assert.Null(reminder.BackgroundJobId));
    }

    private static async Task AssertCrossTenantCustomerOverlapAsync(
        string connectionString,
        BookingScenario scenario)
    {
        await using (var overlapContext = CreateContext(connectionString))
        {
            await Assert.ThrowsAsync<ConflictException>(() =>
                CreateManager(overlapContext).CreateAppointmentAsync(
                    scenario.FirstCustomerId,
                    CreateRequest(
                        Guid.CreateVersion7(),
                        scenario.SecondBusinessId,
                        scenario.SecondEmployeeId,
                        scenario.SecondServiceId,
                        At(2030, 1, 2, 9, 15))));
        }

        await using var adjacentContext = CreateContext(connectionString);
        var adjacentId = await CreateManager(adjacentContext).CreateAppointmentAsync(
            scenario.FirstCustomerId,
            CreateRequest(
                Guid.CreateVersion7(),
                scenario.SecondBusinessId,
                scenario.SecondEmployeeId,
                scenario.SecondServiceId,
                At(2030, 1, 2, 9, 30)));
        Assert.NotEqual(Guid.Empty, adjacentId);
    }

    private static async Task AssertConcurrentReplayAsync(
        string connectionString,
        BookingScenario scenario)
    {
        var bookingRequestId = Guid.CreateVersion7();
        var request = CreateRequest(
            bookingRequestId,
            scenario.SecondBusinessId,
            scenario.SecondEmployeeId,
            scenario.SecondServiceId,
            At(2030, 1, 2, 10, 15),
            "Concurrent retry");
        await using var firstContext = CreateContext(connectionString);
        await using var secondContext = CreateContext(connectionString);

        var appointmentIds = await Task.WhenAll(
            CreateManager(firstContext).CreateAppointmentAsync(
                scenario.SecondCustomerId,
                request),
            CreateManager(secondContext).CreateAppointmentAsync(
                scenario.SecondCustomerId,
                request));

        Assert.Equal(appointmentIds[0], appointmentIds[1]);
        await using var verification = CreateContext(connectionString);
        var appointments = await verification.Appointments
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(item =>
                item.CustomerId == scenario.SecondCustomerId &&
                item.BookingRequestId == bookingRequestId)
            .ToListAsync();
        var appointment = Assert.Single(appointments);
        Assert.Equal(appointmentIds[0], appointment.Id);
        var reminders = await verification.AppointmentReminders
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(reminder => reminder.AppointmentId == appointment.Id)
            .ToListAsync();
        Assert.Equal(2, reminders.Count);
        Assert.All(reminders, reminder => Assert.Null(reminder.BackgroundJobId));
    }

    private static async Task<BookingAttempt> TryBookAfterReleaseAsync(
        AppointmentManager manager,
        Guid customerId,
        CreateAppointmentDto request,
        Task release)
    {
        await release.WaitAsync(TimeSpan.FromSeconds(10));
        try
        {
            return new BookingAttempt(
                await manager.CreateAppointmentAsync(customerId, request),
                Exception: null);
        }
        catch (Exception exception)
        {
            return new BookingAttempt(AppointmentId: null, exception);
        }
    }

    private static async Task<BookingScenario> InitializeScenarioAsync(string connectionString)
    {
        await using var context = CreateContext(connectionString);
        await context.Database.MigrateAsync();

        var firstTenant = Tenant.Create("Idempotency One", $"booking-one-{Guid.NewGuid():N}");
        var secondTenant = Tenant.Create("Idempotency Two", $"booking-two-{Guid.NewGuid():N}");
        var firstOwner = CreateUser("booking-owner-one@ayarla.test");
        var secondOwner = CreateUser("booking-owner-two@ayarla.test");
        var firstEmployeeUser = CreateUser("booking-employee-one@ayarla.test");
        var secondEmployeeUser = CreateUser("booking-employee-two@ayarla.test");
        var firstCustomer = CreateUser("booking-customer-one@ayarla.test");
        var secondCustomer = CreateUser("booking-customer-two@ayarla.test");
        var firstEmployee = Employee.Create(firstTenant.Id, firstEmployeeUser.Id, "First");
        var secondEmployee = Employee.Create(secondTenant.Id, secondEmployeeUser.Id, "Second");
        var firstService = EmployeeServiceEntity.CreateApproved(
            firstTenant.Id,
            firstEmployee.Id,
            "First service",
            30,
            15,
            100m);
        var secondService = EmployeeServiceEntity.CreateApproved(
            secondTenant.Id,
            secondEmployee.Id,
            "Second service",
            30,
            15,
            100m);
        var firstBusiness = CreateBusiness(firstTenant.Id, firstOwner.Id, "First business");
        var secondBusiness = CreateBusiness(secondTenant.Id, secondOwner.Id, "Second business");
        var firstOpenHours = BusinessOpeningHour.CreateOpen(
            firstBusiness.Id,
            DayOfWeek.Wednesday,
            new TimeOnly(9, 0),
            new TimeOnly(10, 0));
        var secondOpenHours = BusinessOpeningHour.CreateOpen(
            secondBusiness.Id,
            DayOfWeek.Wednesday,
            new TimeOnly(9, 0),
            new TimeOnly(12, 0));
        var firstWednesday = EmployeeSchedule.Create(
            firstTenant.Id,
            firstEmployee.Id,
            new DateOnly(2030, 1, 2),
            new TimeOnly(8, 0),
            new TimeOnly(11, 0));
        var firstThursday = EmployeeSchedule.Create(
            firstTenant.Id,
            firstEmployee.Id,
            new DateOnly(2030, 1, 3),
            new TimeOnly(9, 0),
            new TimeOnly(11, 0));
        var secondWednesday = EmployeeSchedule.Create(
            secondTenant.Id,
            secondEmployee.Id,
            new DateOnly(2030, 1, 2),
            new TimeOnly(9, 0),
            new TimeOnly(12, 0));

        context.AddRange(
            firstTenant,
            secondTenant,
            firstOwner,
            secondOwner,
            firstEmployeeUser,
            secondEmployeeUser,
            firstCustomer,
            secondCustomer,
            firstEmployee,
            secondEmployee,
            firstService,
            secondService,
            firstBusiness,
            secondBusiness,
            firstOpenHours,
            secondOpenHours,
            firstWednesday,
            firstThursday,
            secondWednesday);
        await context.SaveChangesAsync();

        return new BookingScenario(
            firstBusiness.Id,
            secondBusiness.Id,
            firstEmployee.Id,
            secondEmployee.Id,
            firstService.Id,
            secondService.Id,
            firstCustomer.Id,
            secondCustomer.Id);
    }

    private static CreateAppointmentDto CreateRequest(
        Guid bookingRequestId,
        Guid businessId,
        Guid employeeId,
        Guid serviceId,
        DateTimeOffset startAt,
        string? customerNote = null) => new()
    {
        BookingRequestId = bookingRequestId,
        BusinessId = businessId,
        EmployeeId = employeeId,
        EmployeeServiceId = serviceId,
        StartAt = startAt,
        CustomerNote = customerNote
    };

    private static AppointmentManager CreateManager(
        AppDbContext context,
        DateTimeOffset? now = null) => new(
        context,
        new FixedTimeProvider(now ?? Now),
        new AppointmentLifecycleOptions());

    private static Business CreateBusiness(Guid tenantId, Guid ownerId, string name) => new()
    {
        TenantId = tenantId,
        OwnerId = ownerId,
        VerificationStatus = Ayarla.Domain.Enums.BusinessVerificationStatus.Verified,
        Name = name,
        Category = "Test",
        Location = new Point(29.03, 40.99) { SRID = 4326 },
        City = "Istanbul",
        District = "Kadikoy",
        Neighborhood = "Caferaga",
        Street = "Test Street",
        AddressDetail = "1",
        TimeZoneId = "UTC"
    };

    private static AppUser CreateUser(string email) => new()
    {
        FirstName = "Booking",
        LastName = "Tester",
        Email = email,
        NormalizedEmail = email.ToUpperInvariant(),
        PasswordHash = "integration-test"
    };

    private static DateTimeOffset At(int year, int month, int day, int hour, int minute) =>
        new(year, month, day, hour, minute, 0, TimeSpan.Zero);

    private static string CreateIsolatedDatabaseConnectionString(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString)
        {
            InitialCatalog = $"Ayarla_BookingIdempotency_{Guid.NewGuid():N}"
        };
        return builder.ConnectionString;
    }

    private static AppDbContext CreateContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(connectionString, sqlServer => sqlServer.UseNetTopologySuite())
            .Options;
        return new AppDbContext(options, new TestTenantService());
    }

    private sealed record BookingScenario(
        Guid FirstBusinessId,
        Guid SecondBusinessId,
        Guid FirstEmployeeId,
        Guid SecondEmployeeId,
        Guid FirstServiceId,
        Guid SecondServiceId,
        Guid FirstCustomerId,
        Guid SecondCustomerId);

    private sealed record BookingAttempt(Guid? AppointmentId, Exception? Exception);

    private sealed class TestTenantService : ITenantService
    {
        public Guid? GetTenantId() => null;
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

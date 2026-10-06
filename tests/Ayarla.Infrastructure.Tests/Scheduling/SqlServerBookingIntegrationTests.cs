using Ayarla.Application.DTOs.Appointment;
using Ayarla.Application.DTOs.Review;
using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Interfaces.Notifications;
using Ayarla.Application.Models.Notifications;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.Infrastructure.Services;
using Ayarla.Infrastructure.Tests;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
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
            await AssertBusinessBoundaryAsync(databaseConnectionString, scenario);
            await AssertConcurrentBookingAsync(databaseConnectionString, scenario);
        }
        finally
        {
            await using var cleanup = CreateContext(databaseConnectionString, null);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    [SqlServerFact]
    public async Task Concurrent_customer_cancellation_returns_a_conflict_for_the_loser()
    {
        var serverConnectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable)
            ?? throw new InvalidOperationException(
                $"{ConnectionStringVariable} was removed after test discovery.");
        var databaseConnectionString = CreateIsolatedDatabaseConnectionString(
            serverConnectionString);

        try
        {
            var scenario = await InitializeScenarioAsync(databaseConnectionString);
            Guid appointmentId;
            await using (var seedContext = CreateContext(databaseConnectionString, null))
            {
                var appointment = Appointment.Create(
                    scenario.FirstTenantId,
                    scenario.FirstCustomerId,
                    scenario.EmployeeId,
                    scenario.ServiceId,
                    Now.UtcDateTime.AddDays(2),
                    Now.UtcDateTime.AddDays(2).AddMinutes(30),
                    Now.UtcDateTime.AddDays(2).AddMinutes(45),
                    500m,
                    customerNote: null,
                    Now.UtcDateTime,
                    Now.UtcDateTime.AddHours(12),
                    Guid.CreateVersion7());
                seedContext.Appointments.Add(appointment);
                await seedContext.SaveChangesAsync();
                appointmentId = appointment.Id;
            }

            var saveBarrier = new CoordinatedSaveChangesInterceptor(participantCount: 2);
            await using var firstContext = CreateContext(
                databaseConnectionString,
                tenantId: null,
                interceptor: saveBarrier);
            await using var secondContext = CreateContext(
                databaseConnectionString,
                tenantId: null,
                interceptor: saveBarrier);
            var firstManager = new AppointmentManager(
                firstContext,
                new FixedTimeProvider(Now.AddMinutes(1)),
                new AppointmentLifecycleOptions());
            var secondManager = new AppointmentManager(
                secondContext,
                new FixedTimeProvider(Now.AddMinutes(1)),
                new AppointmentLifecycleOptions());

            var outcomes = await Task.WhenAll(
                TryCancelAsync(firstManager, scenario.FirstCustomerId, appointmentId),
                TryCancelAsync(secondManager, scenario.FirstCustomerId, appointmentId));

            Assert.Single(outcomes, outcome => outcome is null);
            Assert.Single(outcomes, outcome => outcome is ConflictException);

            await using var verification = CreateContext(databaseConnectionString, null);
            var appointmentStatus = await verification.Appointments
                .IgnoreQueryFilters()
                .Where(appointment => appointment.Id == appointmentId)
                .Select(appointment => appointment.Status)
                .SingleAsync();
            Assert.Equal(AppointmentStatus.Canceled, appointmentStatus);
            Assert.Equal(2, await verification.AppointmentStatusHistories
                .IgnoreQueryFilters()
                .CountAsync(history => history.AppointmentId == appointmentId));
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
        var firstBusiness = new Business
        {
            TenantId = firstTenant.Id,
            OwnerId = owner.Id,
            VerificationStatus = Ayarla.Domain.Enums.BusinessVerificationStatus.Verified,
            Name = "First Business",
            Category = "Barber",
            Location = new Point(29.03, 40.99) { SRID = 4326 },
            City = "Istanbul",
            District = "Kadikoy",
            Neighborhood = "Caferaga",
            Street = "Test Street",
            AddressDetail = "1",
            TimeZoneId = "Europe/Istanbul"
        };
        var secondBusiness = new Business
        {
            TenantId = secondTenant.Id,
            OwnerId = owner.Id,
            VerificationStatus = Ayarla.Domain.Enums.BusinessVerificationStatus.Verified,
            Name = "Second Business",
            Category = "Salon",
            Location = new Point(29.00, 41.04) { SRID = 4326 },
            City = "Istanbul",
            District = "Besiktas",
            Neighborhood = "Sinanpasa",
            Street = "Test Street",
            AddressDetail = "2",
            TimeZoneId = "Europe/Istanbul"
        };
        var firstBusinessHours = BusinessOpeningHour.CreateOpen(
            firstBusiness.Id,
            DayOfWeek.Wednesday,
            new TimeOnly(9, 0),
            new TimeOnly(13, 0));

        context.AddRange(
            firstTenant,
            secondTenant,
            owner,
            firstEmployeeUser,
            secondEmployeeUser,
            firstCustomer,
            secondCustomer,
            firstBusiness,
            secondBusiness,
            firstBusinessHours,
            firstEmployee,
            secondEmployee,
            service,
            schedule);
        await context.SaveChangesAsync();

        return new BookingScenario(
            firstTenant.Id,
            secondTenant.Id,
            firstBusiness.Id,
            secondBusiness.Id,
            owner.Id,
            firstEmployeeUser.Id,
            firstEmployee.Id,
            service.Id,
            firstCustomer.Id,
            secondCustomer.Id);
    }

    private static async Task AssertBusinessBoundaryAsync(
        string connectionString,
        BookingScenario scenario)
    {
        await using var context = CreateContext(connectionString, null);
        var manager = new AppointmentManager(
            context,
            new FixedTimeProvider(Now),
            new AppointmentLifecycleOptions());
        var mismatchedRequest = new CreateAppointmentDto
        {
            BookingRequestId = Guid.CreateVersion7(),
            BusinessId = scenario.SecondBusinessId,
            EmployeeId = scenario.EmployeeId,
            EmployeeServiceId = scenario.ServiceId,
            StartAt = new DateTimeOffset(2030, 1, 2, 7, 0, 0, TimeSpan.Zero)
        };

        await Assert.ThrowsAsync<ResourceNotFoundException>(() =>
            manager.CreateAppointmentAsync(scenario.FirstCustomerId, mismatchedRequest));

        await using var verification = CreateContext(connectionString, null);
        Assert.Empty(await verification.Appointments
            .IgnoreQueryFilters()
            .AsNoTracking()
            .ToListAsync());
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
        var firstManager = new AppointmentManager(
            firstContext,
            new FixedTimeProvider(Now),
            new AppointmentLifecycleOptions());
        var secondManager = new AppointmentManager(
            secondContext,
            new FixedTimeProvider(Now),
            new AppointmentLifecycleOptions());
        var request = new CreateAppointmentDto
        {
            BookingRequestId = Guid.CreateVersion7(),
            BusinessId = scenario.FirstBusinessId,
            EmployeeId = scenario.EmployeeId,
            EmployeeServiceId = scenario.ServiceId,
            StartAt = new DateTimeOffset(2030, 1, 2, 7, 0, 0, TimeSpan.Zero)
        };

        var outcomes = await Task.WhenAll(
            TryBookAsync(firstManager, scenario.FirstCustomerId, request),
            TryBookAsync(secondManager, scenario.SecondCustomerId, request));

        Assert.Single(outcomes, outcome => outcome is null);
        Assert.Single(outcomes, outcome => outcome is ConflictException);

        await using var verification = CreateContext(connectionString, null);
        var appointments = await verification.Appointments
            .IgnoreQueryFilters()
            .Where(appointment =>
                appointment.TenantId == scenario.FirstTenantId &&
                appointment.EmployeeId == scenario.EmployeeId)
            .ToListAsync();
        var appointment = Assert.Single(appointments);
        Assert.Equal(request.StartAt.UtcDateTime, appointment.StartAtUtc);
        Assert.Equal(DateTimeKind.Utc, appointment.StartAtUtc.Kind);
        Assert.Equal(DateTimeKind.Utc, appointment.EndAtUtc.Kind);
        Assert.Equal(DateTimeKind.Utc, appointment.ReservedUntilUtc.Kind);
        Assert.Equal(Now.UtcDateTime.AddMinutes(720), appointment.ApprovalDeadlineAtUtc);
        Assert.Equal(AppointmentStatusReason.Created, appointment.StatusReason);
        var reminders = await verification.AppointmentReminders
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(reminder => reminder.AppointmentId == appointment.Id)
            .OrderBy(reminder => reminder.DueAtUtc)
            .ToListAsync();
        Assert.Equal(2, reminders.Count);
        Assert.Equal(
            [AppointmentReminderType.OneDayBefore, AppointmentReminderType.TwoHoursBefore],
            reminders.Select(reminder => reminder.Type).ToArray());
        Assert.All(reminders, reminder => Assert.Equal(appointment.CustomerId, reminder.RecipientUserId));
        Assert.All(reminders, reminder => Assert.Null(reminder.BackgroundJobId));
        var createdHistory = Assert.Single(await verification.AppointmentStatusHistories
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(history => history.AppointmentId == appointment.Id)
            .ToListAsync());
        Assert.Null(createdHistory.FromStatus);
        Assert.Equal(AppointmentStatus.Pending, createdHistory.ToStatus);
        Assert.Equal(AppointmentActorType.Customer, createdHistory.ActorType);
        Assert.Equal(appointment.CustomerId, createdHistory.ActorUserId);

        await AssertCustomerReadAndCancellationAsync(
            connectionString,
            scenario,
            appointment.CustomerId,
            appointment.Id);
        await AssertLifecycleConcurrencyAsync(connectionString, scenario, appointment.CustomerId);
        await AssertEmployeePortalAsync(connectionString, scenario, appointment.Id);

        verification.AppointmentStatusHistories.Add(appointment.TransitionTo(
            AppointmentLifecycleAction.Approve,
            AppointmentActorType.BusinessOwner,
            scenario.OwnerId,
            AppointmentStatusReason.Approved,
            reasonNote: null,
            Now.UtcDateTime));
        verification.AppointmentStatusHistories.Add(appointment.TransitionTo(
            AppointmentLifecycleAction.CheckIn,
            AppointmentActorType.Employee,
            scenario.FirstEmployeeUserId,
            AppointmentStatusReason.CheckedIn,
            reasonNote: null,
            appointment.StartAtUtc));
        verification.AppointmentStatusHistories.Add(appointment.TransitionTo(
            AppointmentLifecycleAction.StartService,
            AppointmentActorType.Employee,
            scenario.FirstEmployeeUserId,
            AppointmentStatusReason.ServiceStarted,
            reasonNote: null,
            appointment.StartAtUtc));
        verification.AppointmentStatusHistories.Add(appointment.TransitionTo(
            AppointmentLifecycleAction.Complete,
            AppointmentActorType.Employee,
            scenario.FirstEmployeeUserId,
            AppointmentStatusReason.ServiceCompleted,
            reasonNote: null,
            appointment.EndAtUtc));
        await verification.SaveChangesAsync();

        await using var reviewContext = CreateContext(connectionString, null);
        var reviewManager = new ReviewManager(
            reviewContext,
            new FixedTimeProvider(Now.AddMinutes(2)),
            new SecurityAuditWriter(reviewContext));
        await reviewManager.CreateReviewAsync(appointment.CustomerId, new CreateReviewDto
        {
            BusinessId = scenario.FirstBusinessId,
            AppointmentId = appointment.Id,
            Rating = 5,
            Comment = "Excellent"
        });
        var reviews = await reviewManager.GetBusinessReviewsAsync(scenario.FirstBusinessId);
        Assert.Single(reviews);
        var business = await reviewContext.Businesses
            .AsNoTracking()
            .SingleAsync(item => item.Id == scenario.FirstBusinessId);
        Assert.Equal(5, business.AverageRating);
        Assert.Equal(1, business.ReviewCount);
    }

    private static async Task AssertCustomerReadAndCancellationAsync(
        string connectionString,
        BookingScenario scenario,
        Guid appointmentOwnerId,
        Guid existingAppointmentId)
    {
        var otherCustomerId = appointmentOwnerId == scenario.FirstCustomerId
            ? scenario.SecondCustomerId
            : scenario.FirstCustomerId;
        await using var context = CreateContext(connectionString, null);
        var manager = new AppointmentManager(
            context,
            new FixedTimeProvider(Now),
            new AppointmentLifecycleOptions());
        var canceledAppointmentId = await manager.CreateAppointmentAsync(
            appointmentOwnerId,
            new CreateAppointmentDto
            {
                BookingRequestId = Guid.CreateVersion7(),
                BusinessId = scenario.FirstBusinessId,
                EmployeeId = scenario.EmployeeId,
                EmployeeServiceId = scenario.ServiceId,
                StartAt = new DateTimeOffset(2030, 1, 2, 7, 45, 0, TimeSpan.Zero),
                CustomerNote = "Please be on time"
            });

        var ownerAppointments = await manager.GetCustomerAppointmentsAsync(appointmentOwnerId);
        Assert.Equal(2, ownerAppointments.Count);
        Assert.Contains(ownerAppointments, item => item.AppointmentId == existingAppointmentId);
        var cancelable = Assert.Single(
            ownerAppointments,
            item => item.AppointmentId == canceledAppointmentId);
        Assert.Equal("First Business", cancelable.BusinessName);
        Assert.Equal("Haircut", cancelable.ServiceName);
        Assert.True(cancelable.CanCancel);
        Assert.Equal(
            cancelable.StartAtUtc.AddMinutes(-120),
            cancelable.CancelUntilUtc);
        Assert.Equal(
            [AppointmentLifecycleAction.Cancel],
            cancelable.AllowedActions);
        Assert.False(cancelable.CanReview);
        Assert.Empty(await manager.GetCustomerAppointmentsAsync(otherCustomerId));

        await using (var cutoffContext = CreateContext(connectionString, null))
        {
            var cutoffManager = new AppointmentManager(
                cutoffContext,
                new FixedTimeProvider(cancelable.CancelUntilUtc),
                new AppointmentLifecycleOptions());
            var atCutoff = Assert.Single(
                await cutoffManager.GetCustomerAppointmentsAsync(appointmentOwnerId),
                item => item.AppointmentId == canceledAppointmentId);
            Assert.False(atCutoff.CanCancel);
            Assert.Empty(atCutoff.AllowedActions);
            await Assert.ThrowsAsync<ConflictException>(() =>
                cutoffManager.CancelCustomerAppointmentAsync(
                    appointmentOwnerId,
                    canceledAppointmentId,
                    new CancelCustomerAppointmentDto { Reason = "Too late now." }));
        }

        await Assert.ThrowsAsync<ResourceNotFoundException>(() =>
            manager.CancelCustomerAppointmentAsync(
                otherCustomerId,
                canceledAppointmentId,
                new CancelCustomerAppointmentDto { Reason = "Not my appointment." }));
        await manager.CancelCustomerAppointmentAsync(
            appointmentOwnerId,
            canceledAppointmentId,
            new CancelCustomerAppointmentDto { Reason = "Plans changed." });

        await using var verification = CreateContext(connectionString, null);
        var canceled = await verification.Appointments
            .IgnoreQueryFilters()
            .AsNoTracking()
            .SingleAsync(item => item.Id == canceledAppointmentId);
        Assert.Equal(AppointmentStatus.Canceled, canceled.Status);
        var canceledReminders = await verification.AppointmentReminders
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(reminder => reminder.AppointmentId == canceledAppointmentId)
            .ToListAsync();
        Assert.NotEmpty(canceledReminders);
        Assert.All(
            canceledReminders,
            reminder => Assert.Equal(ReminderDeliveryStatus.Suppressed, reminder.Status));
    }

    private static async Task AssertEmployeePortalAsync(
        string connectionString,
        BookingScenario scenario,
        Guid existingAppointmentId)
    {
        await using var context = CreateContext(connectionString, scenario.FirstTenantId);
        var portal = new EmployeePortalService(
            context,
            new AppointmentLifecycleOptions(),
            new AppointmentNoShowOptions(),
            new FixedTimeProvider(Now));

        var profile = await portal.GetProfileAsync(scenario.FirstEmployeeUserId);
        Assert.Equal(scenario.EmployeeId, profile.Id);
        Assert.Equal("Barber", profile.Title);

        var appointments = await portal.GetAppointmentsAsync(
            scenario.FirstEmployeeUserId,
            new DateOnly(2030, 1, 2));
        Assert.Contains(appointments, appointment => appointment.Id == existingAppointmentId);
        Assert.All(appointments, appointment => Assert.Equal("Test User", appointment.EmployeeName));

        var services = await portal.GetServicesAsync(scenario.FirstEmployeeUserId);
        var service = Assert.Single(services);
        Assert.Equal(scenario.ServiceId, service.Id);
        Assert.Equal(ServiceApprovalStatus.Approved, service.ApprovalStatus);
    }

    private static async Task AssertLifecycleConcurrencyAsync(
        string connectionString,
        BookingScenario scenario,
        Guid customerId)
    {
        Guid appointmentId;
        await using (var bookingContext = CreateContext(connectionString, null))
        {
            var bookingManager = new AppointmentManager(
                bookingContext,
                new FixedTimeProvider(Now),
                new AppointmentLifecycleOptions());
            appointmentId = await bookingManager.CreateAppointmentAsync(
                customerId,
                new CreateAppointmentDto
                {
                    BookingRequestId = Guid.CreateVersion7(),
                    BusinessId = scenario.FirstBusinessId,
                    EmployeeId = scenario.EmployeeId,
                    EmployeeServiceId = scenario.ServiceId,
                    StartAt = new DateTimeOffset(2030, 1, 2, 7, 45, 0, TimeSpan.Zero)
                });
        }

        var saveBarrier = new CoordinatedSaveChangesInterceptor(participantCount: 2);
        await using var approveContext = CreateContext(
            connectionString,
            scenario.FirstTenantId,
            saveBarrier);
        await using var rejectContext = CreateContext(
            connectionString,
            scenario.FirstTenantId,
            saveBarrier);
        var approveManager = CreateLifecycleManager(approveContext);
        var rejectManager = CreateLifecycleManager(rejectContext);

        var outcomes = await Task.WhenAll(
            TryTransitionAsync(
                approveManager,
                scenario.OwnerId,
                appointmentId,
                new AppointmentLifecycleTransitionDto
                {
                    Action = AppointmentLifecycleAction.Approve
                }),
            TryTransitionAsync(
                rejectManager,
                scenario.OwnerId,
                appointmentId,
                new AppointmentLifecycleTransitionDto
                {
                    Action = AppointmentLifecycleAction.Reject,
                    Reason = "The requested slot is unavailable."
                }));

        Assert.Single(outcomes, outcome => outcome is null);
        Assert.Single(outcomes, outcome => outcome is ConflictException);

        await using var verification = CreateContext(connectionString, null);
        var appointment = await verification.Appointments
            .IgnoreQueryFilters()
            .AsNoTracking()
            .SingleAsync(item => item.Id == appointmentId);
        Assert.True(
            appointment.Status is AppointmentStatus.Approved or AppointmentStatus.Canceled);
        var histories = await verification.AppointmentStatusHistories
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(history => history.AppointmentId == appointmentId)
            .OrderBy(history => history.ChangedAtUtc)
            .ToListAsync();
        Assert.Equal(2, histories.Count);
        Assert.Equal(AppointmentStatus.Pending, histories[0].ToStatus);
        Assert.Equal(appointment.Status, histories[1].ToStatus);
        var reminders = await verification.AppointmentReminders
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(reminder => reminder.AppointmentId == appointmentId)
            .ToListAsync();
        Assert.All(
            reminders,
            reminder => Assert.Equal(
                appointment.Status == AppointmentStatus.Canceled
                    ? ReminderDeliveryStatus.Suppressed
                    : ReminderDeliveryStatus.Pending,
                reminder.Status));
    }

    private static AppointmentLifecycleManager CreateLifecycleManager(AppDbContext context) => new(
        context,
        new AppointmentLifecycleOptions(),
        new AppointmentNoShowOptions(),
        new NoOpReminderScheduleService(),
        new NoOpPushNotificationGateway(),
        new SecurityAuditWriter(context),
        new FixedTimeProvider(Now.AddMinutes(1)),
        NullLogger<AppointmentLifecycleManager>.Instance);

    private static async Task<Exception?> TryTransitionAsync(
        AppointmentLifecycleManager manager,
        Guid actorUserId,
        Guid appointmentId,
        AppointmentLifecycleTransitionDto request)
    {
        try
        {
            await manager.TransitionAsync(
                actorUserId,
                isOwner: true,
                appointmentId,
                request);
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    private static async Task<Exception?> TryCancelAsync(
        AppointmentManager manager,
        Guid customerId,
        Guid appointmentId)
    {
        try
        {
            await manager.CancelCustomerAppointmentAsync(
                customerId,
                appointmentId,
                new CancelCustomerAppointmentDto { Reason = "Customer plans changed." });
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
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

    private static AppDbContext CreateContext(
        string connectionString,
        Guid? tenantId,
        IInterceptor? interceptor = null)
    {
        var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(connectionString, sqlServer => sqlServer.UseNetTopologySuite());
        if (interceptor is not null)
        {
            optionsBuilder.AddInterceptors(interceptor);
        }

        return new AppDbContext(optionsBuilder.Options, new TestTenantService(tenantId));
    }

    private sealed record BookingScenario(
        Guid FirstTenantId,
        Guid SecondTenantId,
        Guid FirstBusinessId,
        Guid SecondBusinessId,
        Guid OwnerId,
        Guid FirstEmployeeUserId,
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

    private sealed class NoOpReminderScheduleService : IAppointmentReminderScheduleService
    {
        public Task TryScheduleAsync(
            IReadOnlyCollection<Guid> reminderIds,
            CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task ReconcileAsync(CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class NoOpPushNotificationGateway : IUserPushNotificationGateway
    {
        public Task SendAsync(
            UserPushNotification notification,
            CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class CoordinatedSaveChangesInterceptor : SaveChangesInterceptor
    {
        private readonly int _participantCount;
        private readonly TaskCompletionSource _release = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrived;

        public CoordinatedSaveChangesInterceptor(int participantCount)
        {
            _participantCount = participantCount;
        }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref _arrived) == _participantCount)
            {
                _release.TrySetResult();
            }

            await _release.Task.WaitAsync(
                TimeSpan.FromSeconds(15),
                cancellationToken);
            return result;
        }
    }

}

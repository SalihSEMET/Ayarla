using Ayarla.Application.Interfaces;
using Ayarla.Application.Interfaces.Notifications;
using Ayarla.Application.Models.Notifications;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.Infrastructure.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NetTopologySuite.Geometries;
using EmployeeServiceEntity = Ayarla.Domain.Entities.Tenant.EmployeeService;

namespace Ayarla.Infrastructure.Tests.Notifications;

public sealed class SqlServerAppointmentReminderIntegrationTests
{
    private const string ConnectionStringVariable = "AYARLA_TEST_SQLSERVER";
    private static readonly DateTimeOffset Now = new(
        2030,
        1,
        1,
        8,
        0,
        0,
        TimeSpan.Zero);

    [SqlServerFact]
    public async Task Reminder_reconciliation_dispatch_and_retry_are_durable_and_idempotent()
    {
        var serverConnectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable)
            ?? throw new InvalidOperationException(
                $"{ConnectionStringVariable} was removed after test discovery.");
        var connectionString = CreateIsolatedDatabaseConnectionString(serverConnectionString);

        try
        {
            var scenario = await InitializeScenarioAsync(connectionString);
            var jobScheduler = new RecordingJobScheduler();
            await using (var schedulingContext = CreateContext(connectionString, null))
            {
                var scheduleService = new AppointmentReminderScheduleService(
                    schedulingContext,
                    jobScheduler,
                    new FixedTimeProvider(Now),
                    NullLogger<AppointmentReminderScheduleService>.Instance);
                await scheduleService.ReconcileAsync();
            }

            Assert.Equal(2, jobScheduler.Scheduled.Count);
            await using (var verification = CreateContext(connectionString, null))
            {
                var scheduledReminders = await verification.AppointmentReminders
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .ToListAsync();
                Assert.All(
                    scheduledReminders.Where(reminder =>
                        reminder.Id != scenario.SuppressedReminderId &&
                        reminder.Id != scenario.PendingReminderId),
                    reminder => Assert.False(string.IsNullOrWhiteSpace(reminder.BackgroundJobId)));
                Assert.All(
                    scheduledReminders.Where(reminder =>
                        reminder.Id == scenario.SuppressedReminderId ||
                        reminder.Id == scenario.PendingReminderId),
                    reminder => Assert.Null(reminder.BackgroundJobId));
            }

            var gateway = new RecordingGateway { FailNextAttempt = true };
            await using (var dispatchContext = CreateContext(connectionString, null))
            {
                var dispatcher = new AppointmentReminderDispatcher(
                    dispatchContext,
                    gateway,
                    new FixedTimeProvider(Now));
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    dispatcher.DispatchAsync(scenario.RetryReminderId));
            }

            await using (var retryContext = CreateContext(connectionString, null))
            {
                var dispatcher = new AppointmentReminderDispatcher(
                    retryContext,
                    gateway,
                    new FixedTimeProvider(Now.AddMinutes(1)));
                await dispatcher.DispatchAsync(scenario.RetryReminderId);
                await dispatcher.DispatchAsync(scenario.RetryReminderId);
            }

            await using (var directContext = CreateContext(connectionString, null))
            {
                var dispatcher = new AppointmentReminderDispatcher(
                    directContext,
                    gateway,
                    new FixedTimeProvider(Now));
                await dispatcher.DispatchAsync(scenario.DirectReminderId);
                await dispatcher.DispatchAsync(scenario.SuppressedReminderId);
                await dispatcher.DispatchAsync(scenario.PendingReminderId);
            }

            Assert.Equal(2, gateway.Notifications.Count);
            Assert.Equal(2, gateway.Notifications.Select(item => item.IdempotencyKey).Distinct().Count());
            await using var finalContext = CreateContext(connectionString, null);
            var reminders = await finalContext.AppointmentReminders
                .IgnoreQueryFilters()
                .AsNoTracking()
                .OrderBy(reminder => reminder.Type)
                .ToListAsync();
            Assert.Equal(
                2,
                reminders.Count(reminder => reminder.Status == ReminderDeliveryStatus.Delivered));
            Assert.Equal(
                ReminderDeliveryStatus.Suppressed,
                reminders.Single(item => item.Id == scenario.SuppressedReminderId).Status);
            Assert.Equal(
                ReminderDeliveryStatus.Suppressed,
                reminders.Single(item => item.Id == scenario.PendingReminderId).Status);
            Assert.Equal(2, reminders.Single(item => item.Id == scenario.RetryReminderId).AttemptCount);

            var queryService = new AppointmentReminderQueryService(finalContext);
            Assert.Equal(4, (await queryService.GetForCustomerAsync(scenario.CustomerId)).Count);
            Assert.Empty(await finalContext.AppointmentReminders.AsNoTracking().ToListAsync());
        }
        finally
        {
            await using var cleanup = CreateContext(connectionString, null);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    private static async Task<ReminderScenario> InitializeScenarioAsync(string connectionString)
    {
        await using var context = CreateContext(connectionString, null);
        await context.Database.MigrateAsync();

        var tenant = Tenant.Create("Reminder Tenant", $"reminder-{Guid.CreateVersion7():N}");
        var owner = CreateUser("reminder-owner@ayarla.test");
        var employeeUser = CreateUser("reminder-employee@ayarla.test");
        var customer = CreateUser("reminder-customer@ayarla.test");
        var employee = Employee.Create(tenant.Id, employeeUser.Id, "Barber");
        var service = EmployeeServiceEntity.CreateApproved(
            tenant.Id,
            employee.Id,
            "Haircut",
            30,
            10,
            500m);
        var business = CreateBusiness(tenant.Id, owner.Id);
        var startAtUtc = Now.UtcDateTime.AddDays(1);
        var appointment = Appointment.Create(
            tenant.Id,
            customer.Id,
            employee.Id,
            service.Id,
            startAtUtc,
            startAtUtc.AddMinutes(30),
            startAtUtc.AddMinutes(40),
            500m,
            null,
            Now.UtcDateTime,
            startAtUtc);
        appointment.TransitionTo(
            AppointmentLifecycleAction.Approve,
            AppointmentActorType.BusinessOwner,
            owner.Id,
            AppointmentStatusReason.Approved,
            reasonNote: null,
            Now.UtcDateTime);
        var directReminder = AppointmentReminder.Create(
            tenant.Id,
            appointment.Id,
            customer.Id,
            AppointmentReminderType.OneDayBefore,
            Now.UtcDateTime,
            startAtUtc);
        var retryReminder = AppointmentReminder.Create(
            tenant.Id,
            appointment.Id,
            customer.Id,
            AppointmentReminderType.TwoHoursBefore,
            Now.UtcDateTime,
            startAtUtc);
        var canceledStartAtUtc = startAtUtc.AddDays(1);
        var canceledAppointment = Appointment.Create(
            tenant.Id,
            customer.Id,
            employee.Id,
            service.Id,
            canceledStartAtUtc,
            canceledStartAtUtc.AddMinutes(30),
            canceledStartAtUtc.AddMinutes(40),
            500m,
            null,
            Now.UtcDateTime,
            canceledStartAtUtc);
        canceledAppointment.TransitionTo(
            AppointmentLifecycleAction.Cancel,
            AppointmentActorType.Customer,
            customer.Id,
            AppointmentStatusReason.CanceledByCustomer,
            "Customer changed plans.",
            Now.UtcDateTime);
        var suppressedReminder = AppointmentReminder.Create(
            tenant.Id,
            canceledAppointment.Id,
            customer.Id,
            AppointmentReminderType.OneDayBefore,
            Now.UtcDateTime,
            canceledStartAtUtc);
        var pendingStartAtUtc = startAtUtc.AddDays(2);
        var pendingAppointment = Appointment.Create(
            tenant.Id,
            customer.Id,
            employee.Id,
            service.Id,
            pendingStartAtUtc,
            pendingStartAtUtc.AddMinutes(30),
            pendingStartAtUtc.AddMinutes(40),
            500m,
            null,
            Now.UtcDateTime,
            pendingStartAtUtc);
        var pendingReminder = AppointmentReminder.Create(
            tenant.Id,
            pendingAppointment.Id,
            customer.Id,
            AppointmentReminderType.OneDayBefore,
            Now.UtcDateTime,
            pendingStartAtUtc);

        context.AddRange(
            tenant,
            owner,
            employeeUser,
            customer,
            employee,
            service,
            business,
            appointment,
            directReminder,
            retryReminder,
            canceledAppointment,
            suppressedReminder,
            pendingAppointment,
            pendingReminder);
        await context.SaveChangesAsync();
        return new ReminderScenario(
            customer.Id,
            directReminder.Id,
            retryReminder.Id,
            suppressedReminder.Id,
            pendingReminder.Id);
    }

    private static Business CreateBusiness(Guid tenantId, Guid ownerId) => new()
    {
        TenantId = tenantId,
        OwnerId = ownerId,
        VerificationStatus = Ayarla.Domain.Enums.BusinessVerificationStatus.Verified,
        Name = "Reminder Business",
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
        FirstName = "Reminder",
        LastName = "User",
        Email = email,
        NormalizedEmail = email.ToUpperInvariant(),
        PasswordHash = "integration-test"
    };

    private static string CreateIsolatedDatabaseConnectionString(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString)
        {
            InitialCatalog = $"Ayarla_Phase4_Reminders_{Guid.NewGuid():N}"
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

    private sealed record ReminderScenario(
        Guid CustomerId,
        Guid DirectReminderId,
        Guid RetryReminderId,
        Guid SuppressedReminderId,
        Guid PendingReminderId);

    private sealed class RecordingJobScheduler : IAppointmentReminderJobScheduler
    {
        public List<(Guid ReminderId, DateTimeOffset DueAtUtc)> Scheduled { get; } = [];

        public string Schedule(Guid reminderId, DateTimeOffset dueAtUtc)
        {
            Scheduled.Add((reminderId, dueAtUtc));
            return $"job-{Scheduled.Count}";
        }
    }

    private sealed class RecordingGateway : IReminderNotificationGateway
    {
        public bool FailNextAttempt { get; set; }
        public List<AppointmentReminderNotification> Notifications { get; } = [];

        public Task SendAsync(
            AppointmentReminderNotification notification,
            CancellationToken cancellationToken = default)
        {
            if (FailNextAttempt)
            {
                FailNextAttempt = false;
                throw new InvalidOperationException("Simulated provider failure.");
            }

            Notifications.Add(notification);
            return Task.CompletedTask;
        }
    }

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

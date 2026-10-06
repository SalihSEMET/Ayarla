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
using Microsoft.Extensions.Logging.Abstractions;
using NetTopologySuite.Geometries;
using EmployeeServiceEntity = Ayarla.Domain.Entities.Tenant.EmployeeService;

namespace Ayarla.Infrastructure.Tests.Notifications;

public sealed class SqlServerNoShowAutomationIntegrationTests
{
    private const string ConnectionStringVariable = "AYARLA_TEST_SQLSERVER";
    private static readonly DateTimeOffset Now =
        new(2030, 1, 2, 10, 0, 0, TimeSpan.Zero);

    [SqlServerFact]
    public async Task Only_approved_appointments_past_service_end_and_grace_become_no_show_once()
    {
        var serverConnectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable)
            ?? throw new InvalidOperationException(
                $"{ConnectionStringVariable} was removed after test discovery.");
        var connectionString = CreateIsolatedDatabaseConnectionString(serverConnectionString);

        try
        {
            var scenario = await InitializeScenarioAsync(connectionString);
            var push = new RecordingPushGateway();
            await using (var context = CreateContext(connectionString))
            {
                var service = new AppointmentNoShowService(
                    context,
                    new AppointmentNoShowOptions
                    {
                        GracePeriodMinutes = 15,
                        BatchSize = 100
                    },
                    push,
                    new FixedTimeProvider(Now),
                    NullLogger<AppointmentNoShowService>.Instance);

                Assert.Equal(1, await service.ProcessOverdueAsync());
                Assert.Equal(0, await service.ProcessOverdueAsync());
            }

            var notification = Assert.Single(push.Notifications);
            Assert.Equal(scenario.CustomerId, notification.RecipientUserId);
            Assert.Equal("appointment-no-show", notification.Data["type"]);

            var expiryPush = new RecordingPushGateway();
            await using (var context = CreateContext(connectionString))
            {
                var service = new AppointmentPendingExpiryService(
                    context,
                    new AppointmentLifecycleOptions { ExpiryBatchSize = 100 },
                    expiryPush,
                    new FixedTimeProvider(Now),
                    NullLogger<AppointmentPendingExpiryService>.Instance);

                Assert.Equal(1, await service.ProcessExpiredAsync());
                Assert.Equal(0, await service.ProcessExpiredAsync());
            }

            var expiryNotification = Assert.Single(expiryPush.Notifications);
            Assert.Equal(scenario.CustomerId, expiryNotification.RecipientUserId);
            Assert.Equal("appointment-expired", expiryNotification.Data["type"]);
            Assert.Equal(
                $"appointment-expired-{scenario.OverduePendingId:N}",
                expiryNotification.IdempotencyKey);

            await using var verification = CreateContext(connectionString);
            var appointments = await verification.Appointments
                .IgnoreQueryFilters()
                .AsNoTracking()
                .ToDictionaryAsync(item => item.Id);
            Assert.Equal(
                AppointmentStatus.NoShow,
                appointments[scenario.OverdueApprovedId].Status);
            Assert.Equal(
                AppointmentStatus.Approved,
                appointments[scenario.FutureApprovedId].Status);
            Assert.Equal(
                AppointmentStatus.Approved,
                appointments[scenario.InProgressApprovedId].Status);
            Assert.Equal(
                AppointmentStatus.Canceled,
                appointments[scenario.OverduePendingId].Status);
            Assert.Equal(
                AppointmentStatusReason.ApprovalExpired,
                appointments[scenario.OverduePendingId].StatusReason);
            var reminders = await verification.AppointmentReminders
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(item =>
                    item.AppointmentId == scenario.OverdueApprovedId ||
                    item.AppointmentId == scenario.OverduePendingId)
                .ToListAsync();
            Assert.Equal(2, reminders.Count);
            Assert.All(
                reminders,
                reminder => Assert.Equal(ReminderDeliveryStatus.Suppressed, reminder.Status));
            var expiryHistory = await verification.AppointmentStatusHistories
                .IgnoreQueryFilters()
                .AsNoTracking()
                .SingleAsync(history =>
                    history.AppointmentId == scenario.OverduePendingId &&
                    history.Reason == AppointmentStatusReason.ApprovalExpired);
            Assert.Equal(AppointmentActorType.System, expiryHistory.ActorType);
            Assert.Null(expiryHistory.ActorUserId);
            var noShowHistory = await verification.AppointmentStatusHistories
                .IgnoreQueryFilters()
                .AsNoTracking()
                .SingleAsync(history =>
                    history.AppointmentId == scenario.OverdueApprovedId &&
                    history.Reason == AppointmentStatusReason.AutomaticNoShow);
            Assert.Equal(AppointmentActorType.System, noShowHistory.ActorType);
            Assert.Null(noShowHistory.ActorUserId);
            Assert.Equal(Now.UtcDateTime, noShowHistory.ChangedAtUtc);
        }
        finally
        {
            await using var cleanup = CreateContext(connectionString);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    private static async Task<NoShowScenario> InitializeScenarioAsync(string connectionString)
    {
        await using var context = CreateContext(connectionString);
        await context.Database.MigrateAsync();
        var tenant = Tenant.Create("No-show Tenant", $"no-show-{Guid.CreateVersion7():N}");
        var owner = CreateUser("no-show-owner@ayarla.test");
        var employeeUser = CreateUser("no-show-employee@ayarla.test");
        var customer = CreateUser("no-show-customer@ayarla.test");
        var employee = Employee.Create(tenant.Id, employeeUser.Id, "Barber");
        var service = EmployeeServiceEntity.CreateApproved(
            tenant.Id,
            employee.Id,
            "Haircut",
            30,
            0,
            400m);
        var business = new Business
        {
            TenantId = tenant.Id,
            OwnerId = owner.Id,
            VerificationStatus = Ayarla.Domain.Enums.BusinessVerificationStatus.Verified,
            Name = "No-show Business",
            Category = "Barber",
            Location = new Point(29.03, 40.99) { SRID = 4326 },
            City = "Istanbul",
            District = "Kadikoy",
            Neighborhood = "Caferaga",
            Street = "Test Street",
            AddressDetail = "1",
            TimeZoneId = "Europe/Istanbul"
        };
        var overdueStart = Now.UtcDateTime.AddMinutes(-60);
        var overdueApproved = CreateAppointment(
            tenant.Id,
            customer.Id,
            employee.Id,
            service.Id,
            overdueStart);
        overdueApproved.TransitionTo(
            AppointmentLifecycleAction.Approve,
            AppointmentActorType.BusinessOwner,
            owner.Id,
            AppointmentStatusReason.Approved,
            reasonNote: null,
            overdueStart.AddMinutes(-10));
        var futureApproved = CreateAppointment(
            tenant.Id,
            customer.Id,
            employee.Id,
            service.Id,
            Now.UtcDateTime.AddMinutes(30));
        futureApproved.TransitionTo(
            AppointmentLifecycleAction.Approve,
            AppointmentActorType.BusinessOwner,
            owner.Id,
            AppointmentStatusReason.Approved,
            reasonNote: null,
            Now.UtcDateTime.AddMinutes(-5));
        var inProgressStart = Now.UtcDateTime.AddMinutes(-20);
        var inProgressApproved = Appointment.Create(
            tenant.Id,
            customer.Id,
            employee.Id,
            service.Id,
            inProgressStart,
            inProgressStart.AddMinutes(120),
            inProgressStart.AddMinutes(120),
            400m,
            null,
            inProgressStart.AddDays(-1),
            inProgressStart);
        inProgressApproved.TransitionTo(
            AppointmentLifecycleAction.Approve,
            AppointmentActorType.BusinessOwner,
            owner.Id,
            AppointmentStatusReason.Approved,
            reasonNote: null,
            Now.UtcDateTime.AddMinutes(-30));
        var overduePending = CreateAppointment(
            tenant.Id,
            customer.Id,
            employee.Id,
            service.Id,
            overdueStart.AddMinutes(-40));
        var reminder = AppointmentReminder.Create(
            tenant.Id,
            overdueApproved.Id,
            customer.Id,
            AppointmentReminderType.TwoHoursBefore,
            overdueStart.AddHours(-2),
            overdueStart);
        var pendingReminder = AppointmentReminder.Create(
            tenant.Id,
            overduePending.Id,
            customer.Id,
            AppointmentReminderType.OneDayBefore,
            overduePending.StartAtUtc.AddDays(-1),
            overduePending.StartAtUtc);

        context.AddRange(
            tenant,
            owner,
            employeeUser,
            customer,
            employee,
            service,
            business,
            overdueApproved,
            futureApproved,
            inProgressApproved,
            overduePending,
            reminder,
            pendingReminder);
        await context.SaveChangesAsync();
        return new NoShowScenario(
            customer.Id,
            overdueApproved.Id,
            futureApproved.Id,
            inProgressApproved.Id,
            overduePending.Id);
    }

    private static Appointment CreateAppointment(
        Guid tenantId,
        Guid customerId,
        Guid employeeId,
        Guid serviceId,
        DateTime startAtUtc) =>
        Appointment.Create(
            tenantId,
            customerId,
            employeeId,
            serviceId,
            startAtUtc,
            startAtUtc.AddMinutes(30),
            startAtUtc.AddMinutes(30),
            400m,
            null,
            startAtUtc.AddDays(-1),
            startAtUtc);

    private static AppUser CreateUser(string email) => new()
    {
        FirstName = "No-show",
        LastName = "Tester",
        Email = email,
        NormalizedEmail = email.ToUpperInvariant(),
        PasswordHash = "integration-test"
    };

    private static string CreateIsolatedDatabaseConnectionString(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString)
        {
            InitialCatalog = $"Ayarla_NoShow_{Guid.NewGuid():N}"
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

    private sealed record NoShowScenario(
        Guid CustomerId,
        Guid OverdueApprovedId,
        Guid FutureApprovedId,
        Guid InProgressApprovedId,
        Guid OverduePendingId);

    private sealed class RecordingPushGateway : IUserPushNotificationGateway
    {
        public List<UserPushNotification> Notifications { get; } = [];

        public Task SendAsync(
            UserPushNotification notification,
            CancellationToken cancellationToken = default)
        {
            Notifications.Add(notification);
            return Task.CompletedTask;
        }
    }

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

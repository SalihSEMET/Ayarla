using Ayarla.Application.DTOs.Queue;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Interfaces.Notifications;
using Ayarla.Application.Models.Notifications;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.Infrastructure.Services;
using Ayarla.Infrastructure.Tests;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using EmployeeServiceEntity = Ayarla.Domain.Entities.Tenant.EmployeeService;

namespace Ayarla.Infrastructure.Tests.Queue;

public sealed class SqlServerQueueIntegrationTests
{
    private const string ConnectionStringVariable = "AYARLA_TEST_SQLSERVER";
    private static readonly DateTimeOffset Now =
        new(2030, 1, 2, 8, 0, 0, TimeSpan.Zero);

    [SqlServerFact]
    public async Task Concurrent_joins_respect_quota_order_and_customer_ownership()
    {
        var serverConnectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable)
            ?? throw new InvalidOperationException(
                $"{ConnectionStringVariable} was removed after test discovery.");
        var connectionString = CreateIsolatedDatabaseConnectionString(serverConnectionString);

        try
        {
            var scenario = await InitializeScenarioAsync(connectionString);
            var outcomes = await Task.WhenAll(scenario.CustomerIds.Select(customerId =>
                TryJoinAsync(connectionString, scenario, customerId)));

            var joined = outcomes.Where(item => item.Entry is not null)
                .Select(item => item.Entry!)
                .OrderBy(item => item.QueueNumber)
                .ToList();
            Assert.Equal(2, joined.Count);
            Assert.Equal([1, 2], joined.Select(item => item.QueueNumber).ToArray());
            Assert.Single(outcomes, item => item.Error is InvalidOperationException);

            var firstCustomerId = outcomes.Single(item => item.Entry?.QueueNumber == 1).CustomerId;
            var otherCustomerId = outcomes.Single(item => item.Entry?.QueueNumber == 2).CustomerId;
            await using (var ownershipContext = CreateContext(connectionString, null))
            {
                var manager = new QueueManager(ownershipContext, new FixedTimeProvider(Now));
                await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                    manager.CancelAsync(otherCustomerId, joined[0].Id));
                await manager.CancelAsync(firstCustomerId, joined[0].Id);
            }

            var failedCustomer = outcomes.Single(item => item.Entry is null).CustomerId;
            await using (var replacementContext = CreateContext(connectionString, null))
            {
                var manager = new QueueManager(replacementContext, new FixedTimeProvider(Now));
                var replacement = await manager.JoinAsync(failedCustomer, new JoinQueueDto
                {
                    BusinessId = scenario.BusinessId,
                    EmployeeServiceId = scenario.ServiceId
                });
                Assert.Equal(3, replacement.QueueNumber);
                Assert.Equal(1, replacement.PeopleAhead);
                Assert.Equal(30, replacement.EstimatedWaitMinutes);
            }

            await using (var staffContext = CreateContext(connectionString, scenario.TenantId))
            {
                var pushNotifications = new RecordingPushNotificationGateway();
                var manager = new QueueManager(
                    staffContext,
                    new FixedTimeProvider(Now),
                    pushNotifications);
                var called = await manager.CallNextAsync(
                    scenario.CustomerIds[0],
                    scenario.ServiceId,
                    isOwner: true);
                Assert.Equal(2, called.QueueNumber);
                Assert.True(called.CanStart);
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    manager.CallNextAsync(
                        scenario.CustomerIds[0],
                        scenario.ServiceId,
                        isOwner: true));

                var serving = await manager.StartServiceAsync(
                    scenario.CustomerIds[0],
                    called.Id,
                    isOwner: true);
                Assert.True(serving.CanComplete);
                var completed = await manager.CompleteServiceAsync(
                    scenario.CustomerIds[0],
                    serving.Id,
                    isOwner: true);
                Assert.False(completed.CanComplete);

                var next = await manager.CallNextAsync(
                    scenario.CustomerIds[0],
                    scenario.ServiceId,
                    isOwner: true);
                Assert.Equal(3, next.QueueNumber);
                Assert.Equal(2, pushNotifications.Notifications.Count);
                Assert.All(
                    pushNotifications.Notifications,
                    notification => Assert.Equal("queue-called", notification.Data["type"]));
                var staffEntries = await manager.GetStaffEntriesAsync(
                    scenario.CustomerIds[0],
                    new DateOnly(2030, 1, 2),
                    isOwner: true);
                Assert.Equal(3, staffEntries.Count);
            }

            await using var verification = CreateContext(connectionString, null);
            var availability = await new QueueManager(
                verification,
                new FixedTimeProvider(Now)).GetAvailabilityAsync(
                    scenario.BusinessId,
                    scenario.ServiceId);
            Assert.True(availability.IsEnabled);
            Assert.Equal(2, availability.AdmittedCount);
            Assert.Equal(0, availability.RemainingCapacity);
        }
        finally
        {
            await using var cleanup = CreateContext(connectionString, null);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    private static async Task<QueueScenario> InitializeScenarioAsync(string connectionString)
    {
        await using var context = CreateContext(connectionString, null);
        await context.Database.MigrateAsync();

        var tenant = Tenant.Create("Queue Tenant", $"queue-{Guid.CreateVersion7():N}");
        var owner = CreateUser("queue-owner@ayarla.test");
        var employeeUser = CreateUser("queue-employee@ayarla.test");
        var customers = Enumerable.Range(1, 3)
            .Select(index => CreateUser($"queue-customer-{index}@ayarla.test"))
            .ToArray();
        var employee = Employee.Create(tenant.Id, employeeUser.Id, "Barber");
        var service = EmployeeServiceEntity.CreateApproved(
            tenant.Id,
            employee.Id,
            "Walk-in haircut",
            30,
            0,
            400m);
        var policy = EmployeeQueuePolicy.CreateDaily(tenant.Id, employee.Id, service.Id, 2);
        var business = new Business
        {
            TenantId = tenant.Id,
            OwnerId = owner.Id,
            Name = "Queue Business",
            Category = "Barber",
            Location = new Point(29.03, 40.99) { SRID = 4326 },
            City = "Istanbul",
            District = "Kadikoy",
            Neighborhood = "Caferaga",
            Street = "Test Street",
            AddressDetail = "1",
            TimeZoneId = "Europe/Istanbul"
        };

        context.AddRange(tenant, owner, employeeUser, employee, service, policy, business);
        context.AddRange(customers);
        await context.SaveChangesAsync();
        return new QueueScenario(
            tenant.Id,
            business.Id,
            service.Id,
            customers.Select(customer => customer.Id).ToArray());
    }

    private static async Task<JoinOutcome> TryJoinAsync(
        string connectionString,
        QueueScenario scenario,
        Guid customerId)
    {
        await using var context = CreateContext(connectionString, null);
        var manager = new QueueManager(context, new FixedTimeProvider(Now));
        try
        {
            var entry = await manager.JoinAsync(customerId, new JoinQueueDto
            {
                BusinessId = scenario.BusinessId,
                EmployeeServiceId = scenario.ServiceId
            });
            return new JoinOutcome(customerId, entry, null);
        }
        catch (Exception exception)
        {
            return new JoinOutcome(customerId, null, exception);
        }
    }

    private static AppUser CreateUser(string email) => new()
    {
        FirstName = "Queue",
        LastName = "Tester",
        Email = email,
        NormalizedEmail = email.ToUpperInvariant(),
        PasswordHash = "integration-test"
    };

    private static string CreateIsolatedDatabaseConnectionString(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString)
        {
            InitialCatalog = $"Ayarla_Queue_{Guid.NewGuid():N}"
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

    private sealed record QueueScenario(
        Guid TenantId,
        Guid BusinessId,
        Guid ServiceId,
        Guid[] CustomerIds);

    private sealed record JoinOutcome(
        Guid CustomerId,
        QueueEntryDto? Entry,
        Exception? Error);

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

    private sealed class RecordingPushNotificationGateway : IUserPushNotificationGateway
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
}

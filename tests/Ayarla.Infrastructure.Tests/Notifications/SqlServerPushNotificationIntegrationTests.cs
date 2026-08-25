using System.Net;
using System.Text;
using Ayarla.Application.DTOs.Notifications;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Models.Notifications;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.Infrastructure.Services;
using Ayarla.Infrastructure.Tests;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Ayarla.Infrastructure.Tests.Notifications;

public sealed class SqlServerPushNotificationIntegrationTests
{
    private const string ConnectionStringVariable = "AYARLA_TEST_SQLSERVER";
    private static readonly DateTimeOffset Now =
        new(2030, 1, 1, 8, 0, 0, TimeSpan.Zero);

    [SqlServerFact]
    public async Task Registration_is_unique_and_unregistered_tickets_deactivate_tokens()
    {
        var serverConnectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable)
            ?? throw new InvalidOperationException(
                $"{ConnectionStringVariable} was removed after test discovery.");
        var connectionString = CreateIsolatedDatabaseConnectionString(serverConnectionString);

        try
        {
            Guid userId;
            await using (var setup = CreateContext(connectionString))
            {
                await setup.Database.MigrateAsync();
                var user = CreateUser("push-user@ayarla.test");
                setup.Users.Add(user);
                await setup.SaveChangesAsync();
                userId = user.Id;

                var registrations = new PushDeviceService(
                    setup,
                    new FixedTimeProvider(Now));
                await registrations.RegisterAsync(userId, new RegisterPushDeviceDto
                {
                    DeviceInstallationId = "android-tablet",
                    ExpoPushToken = "ExpoPushToken[first-token]",
                    Platform = PushDevicePlatform.Android
                });
                await registrations.RegisterAsync(userId, new RegisterPushDeviceDto
                {
                    DeviceInstallationId = "android-tablet",
                    ExpoPushToken = "ExpoPushToken[rotated-token]",
                    Platform = PushDevicePlatform.Android
                });
            }

            var handler = new RecordingPushHandler();
            await using (var delivery = CreateContext(connectionString))
            {
                var gateway = new ExpoPushNotificationGateway(
                    delivery,
                    new HttpClient(handler),
                    NullLogger<ExpoPushNotificationGateway>.Instance);
                await gateway.SendAsync(new UserPushNotification(
                    userId,
                    "Queue called",
                    "Your queue number is ready.",
                    new Dictionary<string, string> { ["type"] = "queue-called" },
                    "queue-test-1"));
            }

            Assert.Contains("ExpoPushToken[rotated-token]", handler.RequestBody);
            Assert.Contains("queue-test-1", handler.RequestBody);
            Assert.DoesNotContain("first-token", handler.RequestBody);

            await using var verification = CreateContext(connectionString);
            var tokens = await verification.DevicePushTokens
                .IgnoreQueryFilters()
                .OrderBy(item => item.CreatedAt)
                .ToListAsync();
            Assert.Equal(2, tokens.Count);
            Assert.All(tokens, token => Assert.False(token.IsActive));
        }
        finally
        {
            await using var cleanup = CreateContext(connectionString);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    private static AppUser CreateUser(string email) => new()
    {
        FirstName = "Push",
        LastName = "Tester",
        Email = email,
        NormalizedEmail = email.ToUpperInvariant(),
        PasswordHash = "integration-test"
    };

    private static string CreateIsolatedDatabaseConnectionString(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString)
        {
            InitialCatalog = $"Ayarla_Push_{Guid.NewGuid():N}"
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

    private sealed class RecordingPushHandler : HttpMessageHandler
    {
        public string RequestBody { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"data\":[{\"status\":\"error\",\"details\":{\"error\":\"DeviceNotRegistered\"}}]}",
                    Encoding.UTF8,
                    "application/json")
            };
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

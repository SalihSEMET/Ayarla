using System.Net;
using System.Text;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Interfaces.Notifications;
using Ayarla.Application.DTOs.Notifications;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.Infrastructure.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Ayarla.Infrastructure.Tests.Notifications;

// Added for automatic CI. Do not execute locally while the roadmap test pause is active.
public sealed class SqlServerNotificationInboxIntegrationTests
{
    private const string DatabasePrefix = "Ayarla_NotificationInbox_";

    [SqlServerFact]
    public Task Chat_projection_is_atomic_and_inbox_reads_are_user_owned() => WithDatabaseAsync(async connection =>
    {
        var clock = new NotificationClock();
        var customer = User("notification-customer@ayarla.test");
        var owner = User("notification-owner@ayarla.test");
        var tenant = Ayarla.Domain.Entities.Shared.Tenant.Create("Notification tenant", $"notif-{Guid.NewGuid():N}");
        var conversation = Conversation.Create(tenant.Id, customer.Id);
        await using (var setup = Context(connection))
        {
            setup.Users.AddRange(customer, owner);
            setup.Tenants.Add(tenant);
            setup.UserRoleAssignments.Add(UserRoleAssignment.Create(owner.Id, UserRole.BusinessOwner, tenant.Id));
            setup.Conversations.Add(conversation);
            await setup.SaveChangesAsync();
        }
        await using (var writer = Context(connection))
        {
            await using var transaction = await writer.Database.BeginTransactionAsync();
            writer.ChatMessages.Add(ChatMessage.Create(tenant.Id, conversation.Id, customer.Id, Guid.NewGuid(), "Rolled back", clock.Now.UtcDateTime));
            await writer.SaveChangesAsync();
            Assert.Single(await writer.UserNotifications.ToListAsync());
            Assert.Equal(2, await writer.NotificationOutbox.CountAsync());
            await transaction.RollbackAsync();
        }
        await using (var writer = Context(connection))
        {
            Assert.Empty(await writer.UserNotifications.ToListAsync());
            writer.ChatMessages.Add(ChatMessage.Create(tenant.Id, conversation.Id, customer.Id, Guid.NewGuid(), "Committed", clock.Now.UtcDateTime));
            await writer.SaveChangesAsync();
            var notification = Assert.Single(await writer.UserNotifications.ToListAsync());
            Assert.Equal(owner.Id, notification.RecipientUserId);
            Assert.Equal("chat", notification.Category);
            Assert.Equal(conversation.Id, notification.ConversationId);
            Assert.DoesNotContain("Committed", notification.Body); // No message body leaked to push.
            await writer.EnqueueNotificationAsync(owner.Id, tenant.Id, customer.Id, "chat", "chat-message", "Duplicate", "Duplicate",
                "/owner/messages", notification.IdempotencyKey, "{}", clock.Now.UtcDateTime, conversation.Id, CancellationToken.None);
            await writer.SaveChangesAsync();
            Assert.Equal(1, await writer.UserNotifications.CountAsync());
            Assert.Equal(2, await writer.NotificationOutbox.CountAsync());
            var service = new NotificationInboxService(writer, clock);
            Assert.Empty((await service.GetAsync(customer.Id, null, 30, CancellationToken.None)).Items);
            await service.ReadAsync(customer.Id, notification.Id, null, CancellationToken.None);
            Assert.Equal(1, await service.UnreadCountAsync(owner.Id, CancellationToken.None));
            await service.ReadAsync(owner.Id, null, conversation.Id, CancellationToken.None);
            Assert.Equal(0, await service.UnreadCountAsync(owner.Id, CancellationToken.None));
            // Cursor must work with equal timestamps and SQL Server's GUID ordering.
            await writer.EnqueueNotificationAsync(owner.Id, null, null, "queue", "queue-called", "Next", "Next", "/owner", "next-key", "{}",
                notification.OccurredAtUtc, null, CancellationToken.None);
            await writer.SaveChangesAsync();
            var first = await service.GetAsync(owner.Id, null, 1, CancellationToken.None);
            Assert.NotNull(first.NextCursor);
            var second = await service.GetAsync(owner.Id, first.NextCursor, 1, CancellationToken.None);
            Assert.Single(second.Items);
            Assert.NotEqual(first.Items[0].Id, second.Items[0].Id);
        }
    });

    [SqlServerFact]
    public Task Expo_ticket_is_not_delivery_and_receipt_is_checked_without_resending() => WithDatabaseAsync(async connection =>
    {
        var clock = new NotificationClock();
        var handler = new ExpoHandler();
        var userId = await SeedPushAsync(connection, clock);
        var realtime = new RecordingRealtime();
        await using (var delivery = Context(connection))
        {
            var processor = Processor(delivery, handler, realtime, clock);
            await processor.ProcessAsync(CancellationToken.None);
            await processor.ProcessAsync(CancellationToken.None);
            Assert.Equal(1, handler.Sends);
            Assert.Single(realtime.Items);
            var receipt = await delivery.NotificationPushReceipts.AsNoTracking().SingleAsync();
            Assert.Equal(PushReceiptStatus.Accepted, receipt.Status);
            Assert.Equal("ticket-one", receipt.TicketId);
            await processor.CheckReceiptsAsync(CancellationToken.None);
            Assert.Equal(0, handler.Checks);
            clock.Now = clock.Now.AddMinutes(16);
            await processor.CheckReceiptsAsync(CancellationToken.None);
            receipt = await delivery.NotificationPushReceipts.AsNoTracking().SingleAsync();
            Assert.Equal(PushReceiptStatus.ProviderAccepted, receipt.Status);
            Assert.Equal(1, handler.Sends);
            Assert.Equal(1, handler.Checks);
        }
        await using (var preferences = Context(connection))
        {
            var service = new NotificationInboxService(preferences, clock);
            await service.UpdatePreferenceAsync(userId, new NotificationPreferenceDto("appointments", false), CancellationToken.None);
            await preferences.EnqueueNotificationAsync(userId, null, null, "appointments", "appointment-status", "Muted", "Muted", "/customer/appointments",
                "muted-key", "{}", clock.Now.UtcDateTime, null, CancellationToken.None);
            await preferences.SaveChangesAsync();
            await Processor(preferences, handler, realtime, clock).ProcessAsync(CancellationToken.None);
            Assert.Equal(1, handler.Sends);
            Assert.False(realtime.Items.Last().AllowDevicePresentation);
            Assert.Equal(2, await preferences.UserNotifications.CountAsync());
        }
    });

    [SqlServerFact]
    public Task Late_unregistered_receipt_cannot_deactivate_a_reassigned_registration() => WithDatabaseAsync(async connection =>
    {
        var clock = new NotificationClock();
        var handler = new ExpoHandler { UnregisteredReceipt = true };
        await SeedPushAsync(connection, clock);
        await using (var delivery = Context(connection))
            await Processor(delivery, handler, new RecordingRealtime(), clock).ProcessAsync(CancellationToken.None);
        var other = User("notification-other@ayarla.test");
        await using (var reassignment = Context(connection))
        {
            reassignment.Users.Add(other);
            await reassignment.SaveChangesAsync();
            var token = await reassignment.DevicePushTokens.SingleAsync();
            token.Refresh(other.Id, "installation", PushDevicePlatform.Android, clock.Now.UtcDateTime);
            await reassignment.SaveChangesAsync();
        }
        clock.Now = clock.Now.AddMinutes(16);
        await using (var receipts = Context(connection))
        {
            await Processor(receipts, handler, new RecordingRealtime(), clock).CheckReceiptsAsync(CancellationToken.None);
            Assert.Equal(PushReceiptStatus.Failed, (await receipts.NotificationPushReceipts.AsNoTracking().SingleAsync()).Status);
            Assert.Equal(other.Id, (await receipts.DevicePushTokens.AsNoTracking().SingleAsync()).UserId);
        }
    });

    private static async Task<Guid> SeedPushAsync(string connection, NotificationClock clock)
    {
        await using var context = Context(connection);
        var user = User("notification-push@ayarla.test");
        context.Users.Add(user);
        context.DevicePushTokens.Add(DevicePushToken.Register(user.Id, "ExpoPushToken[inbox-test]", "installation", PushDevicePlatform.Android, clock.Now.UtcDateTime));
        await context.EnqueueNotificationAsync(user.Id, null, null, "appointments", "appointment-status", "Appointment", "Updated",
            "/customer/appointments", "appointment-key", "{}", clock.Now.UtcDateTime, null, CancellationToken.None);
        await context.SaveChangesAsync();
        return user.Id;
    }

    private static AppUser User(string email) => new() { FirstName = "Notification", LastName = "Test", Email = email,
        NormalizedEmail = email.ToUpperInvariant(), PasswordHash = "integration-test" };

    private static NotificationOutboxProcessor Processor(AppDbContext context, ExpoHandler handler, RecordingRealtime realtime, NotificationClock clock) =>
        new(context, new HttpClient(handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(10) }, realtime,
            new OfflinePresence(), clock, NullLogger<NotificationOutboxProcessor>.Instance);

    private static AppDbContext Context(string connection) => new(
        new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection, sql => sql.UseNetTopologySuite()).Options, new NoTenant());

    private static async Task WithDatabaseAsync(Func<string, Task> action)
    {
        var server = Environment.GetEnvironmentVariable("AYARLA_TEST_SQLSERVER") ?? throw new InvalidOperationException("CI SQL Server is not configured.");
        var builder = new SqlConnectionStringBuilder(server) { InitialCatalog = DatabasePrefix + Guid.NewGuid().ToString("N") };
        var connection = builder.ConnectionString;
        try
        {
            await using (var migration = Context(connection)) await migration.Database.MigrateAsync();
            await action(connection);
        }
        finally
        {
            if (!builder.InitialCatalog.StartsWith(DatabasePrefix, StringComparison.Ordinal)) throw new InvalidOperationException("Unsafe cleanup target.");
            SqlConnection.ClearAllPools();
            await using var cleanup = Context(connection);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    private sealed class NoTenant : ITenantService { public Guid? GetTenantId() => null; }
    private sealed class NotificationClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2030, 1, 1, 8, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }
    private sealed class RecordingRealtime : INotificationRealtimeGateway
    {
        public List<NotificationInboxDto> Items { get; } = [];
        public Task SendAsync(NotificationInboxDto notification, string dataJson, CancellationToken cancellationToken)
        { Items.Add(notification); return Task.CompletedTask; }
    }
    private sealed class OfflinePresence : INotificationPresence
    {
        public bool IsOnline(Guid userId) => false;
        public void Connect(Guid userId, string connectionId) { }
        public void Disconnect(Guid userId, string connectionId) { }
    }
    private sealed class ExpoHandler : HttpMessageHandler
    {
        public int Sends { get; private set; }
        public int Checks { get; private set; }
        public bool UnregisteredReceipt { get; init; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var receipts = request.RequestUri!.AbsolutePath.EndsWith("getReceipts", StringComparison.Ordinal);
            if (receipts) Checks++; else Sends++;
            var json = receipts ? UnregisteredReceipt
                ? """{"data":{"ticket-one":{"status":"error","details":{"error":"DeviceNotRegistered"}}}}"""
                : """{"data":{"ticket-one":{"status":"ok"}}}"""
                : """{"data":[{"status":"ok","id":"ticket-one"}]}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        }
    }
}

using Ayarla.Application.Exceptions;
using Ayarla.Application.Interfaces;
using Ayarla.Application.Models.Chat;
using Ayarla.Domain.Entities.Shared;
using Ayarla.Domain.Entities.Tenant;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Ayarla.Infrastructure.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace Ayarla.Infrastructure.Tests.Chat;

public sealed class SqlServerChatIntegrationTests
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
    public async Task Conversation_access_is_tenant_bound_and_messages_are_idempotent()
    {
        var serverConnectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable)
            ?? throw new InvalidOperationException(
                $"{ConnectionStringVariable} was removed after test discovery.");
        var connectionString = CreateIsolatedDatabaseConnectionString(serverConnectionString);

        try
        {
            var scenario = await InitializeScenarioAsync(connectionString);
            var customerActor = new ChatActor(
                scenario.CustomerId,
                TenantId: null,
                [UserRole.Customer]);
            var ownerActor = new ChatActor(
                scenario.OwnerId,
                scenario.FirstTenantId,
                [UserRole.BusinessOwner]);
            var employeeActor = new ChatActor(
                scenario.EmployeeUserId,
                scenario.FirstTenantId,
                [UserRole.Employee]);

            await using var customerContext = CreateContext(connectionString, null);
            var customerManager = new ChatManager(customerContext, new FixedTimeProvider(Now));
            await Assert.ThrowsAsync<AuthenticationFailedException>(() =>
                customerManager.StartConversationAsync(
                    Guid.CreateVersion7(),
                    scenario.FirstBusinessId));
            await Assert.ThrowsAsync<ForbiddenException>(() =>
                customerManager.StartConversationAsync(
                    scenario.OwnerId,
                    scenario.FirstBusinessId));
            await Assert.ThrowsAsync<AuthenticationFailedException>(() =>
                customerManager.GetConversationsAsync(new ChatActor(
                    Guid.CreateVersion7(),
                    TenantId: null,
                    [UserRole.Customer])));
            var conversation = await customerManager.StartConversationAsync(
                scenario.CustomerId,
                scenario.FirstBusinessId);
            var clientMessageId = Guid.CreateVersion7();
            var customerMessage = await customerManager.SendMessageAsync(
                customerActor,
                conversation.ConversationId,
                clientMessageId,
                "Hello business");
            var retriedMessage = await customerManager.SendMessageAsync(
                customerActor,
                conversation.ConversationId,
                clientMessageId,
                "Hello business");
            Assert.Equal(customerMessage.MessageId, retriedMessage.MessageId);
            Assert.True(retriedMessage.IsReplay);

            await using (var ownerContext = CreateContext(connectionString, scenario.FirstTenantId))
            {
                var ownerManager = new ChatManager(
                    ownerContext,
                    new FixedTimeProvider(Now.AddMinutes(1)));
                var ownerConversations = await ownerManager.GetConversationsAsync(ownerActor);
                Assert.Equal(conversation.ConversationId, Assert.Single(ownerConversations).ConversationId);
                await ownerManager.SendMessageAsync(
                    ownerActor,
                    conversation.ConversationId,
                    Guid.CreateVersion7(),
                    "Hello customer");
            }

            await using (var staleClockContext = CreateContext(connectionString, null))
            {
                var staleClockManager = new ChatManager(
                    staleClockContext,
                    new FixedTimeProvider(Now));
                await Assert.ThrowsAsync<ConflictException>(() =>
                    staleClockManager.SendMessageAsync(
                        customerActor,
                        conversation.ConversationId,
                        Guid.CreateVersion7(),
                        "Out-of-order message"));
            }

            await using (var employeeContext = CreateContext(connectionString, scenario.FirstTenantId))
            {
                var employeeManager = new ChatManager(
                    employeeContext,
                    new FixedTimeProvider(Now.AddMinutes(2)));
                await employeeManager.EnsureConversationAccessAsync(
                    employeeActor,
                    conversation.ConversationId);
            }

            await using (var unauthorizedContext = CreateContext(connectionString, null))
            {
                var unauthorizedManager = new ChatManager(
                    unauthorizedContext,
                    new FixedTimeProvider(Now));
                var otherCustomerActor = new ChatActor(
                    scenario.OtherCustomerId,
                    TenantId: null,
                    [UserRole.Customer]);
                await Assert.ThrowsAsync<ForbiddenException>(() =>
                    unauthorizedManager.GetMessagesAsync(
                        otherCustomerActor,
                        conversation.ConversationId,
                        beforeUtc: null,
                        pageSize: 50));
            }

            await using (var crossTenantContext = CreateContext(connectionString, scenario.SecondTenantId))
            {
                var crossTenantManager = new ChatManager(
                    crossTenantContext,
                    new FixedTimeProvider(Now));
                var crossTenantActor = new ChatActor(
                    scenario.OwnerId,
                    scenario.SecondTenantId,
                    [UserRole.BusinessOwner]);
                await Assert.ThrowsAsync<ForbiddenException>(() =>
                    crossTenantManager.EnsureConversationAccessAsync(
                        crossTenantActor,
                        conversation.ConversationId));
            }

            var messages = await customerManager.GetMessagesAsync(
                customerActor,
                conversation.ConversationId,
                beforeUtc: null,
                pageSize: 50);
            Assert.Equal(2, messages.Count);
            Assert.Equal(["Hello business", "Hello customer"], messages.Select(message => message.Body));
            Assert.Empty(await customerContext.Conversations.AsNoTracking().ToListAsync());
        }
        finally
        {
            await using var cleanup = CreateContext(connectionString, null);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    [SqlServerFact]
    public async Task Composite_cursor_preserves_equal_timestamps_and_scopes_unread_previews()
    {
        var server = Environment.GetEnvironmentVariable(ConnectionStringVariable)
            ?? throw new InvalidOperationException("SQL Server test configuration is required.");
        var connectionString = CreateIsolatedDatabaseConnectionString(server);
        try
        {
            var scenario = await InitializeScenarioAsync(connectionString);
            var customer = new ChatActor(scenario.CustomerId, null, [UserRole.Customer]);
            var owner = new ChatActor(scenario.OwnerId, scenario.FirstTenantId, [UserRole.BusinessOwner]);
            await using var customerContext = CreateContext(connectionString, null);
            var manager = new ChatManager(customerContext, new FixedTimeProvider(Now));
            var conversation = await manager.StartConversationAsync(scenario.CustomerId, scenario.FirstBusinessId);
            for (var i = 0; i < 3; i++)
                await manager.SendMessageAsync(customer, conversation.ConversationId, Guid.CreateVersion7(), new string('x', 200));
            var newest = await manager.GetMessagesAsync(customer, conversation.ConversationId, null, 2, null);
            Assert.Equal(2, newest.Count);
            var boundary = newest[0];
            var older = await manager.GetMessagesAsync(customer, conversation.ConversationId, boundary.SentAtUtc, 2, boundary.MessageId);
            Assert.Single(older);
            Assert.Equal(3, newest.Concat(older).Select(message => message.MessageId).Distinct().Count());
            Assert.Empty(await manager.GetMessagesAsync(customer, conversation.ConversationId, older[0].SentAtUtc, 2, older[0].MessageId));
            await Assert.ThrowsAsync<RequestValidationException>(() => manager.GetMessagesAsync(customer, conversation.ConversationId, null, 2, boundary.MessageId));
            await using var ownerContext = CreateContext(connectionString, scenario.FirstTenantId);
            var ownerManager = new ChatManager(ownerContext, new FixedTimeProvider(Now));
            var preview = Assert.Single(await ownerManager.GetConversationsAsync(owner));
            Assert.Equal("Chat User", preview.CustomerName);
            Assert.Equal(new string('x', 160), preview.LastMessagePreview);
            Assert.Equal(3, preview.UnreadCount);
            Assert.Equal("Europe/Istanbul", preview.TimeZoneId);
            Assert.Equal(0, Assert.Single(await manager.GetConversationsAsync(customer)).UnreadCount);
        }
        finally
        {
            await using var cleanup = CreateContext(connectionString, null);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    private static async Task<ChatScenario> InitializeScenarioAsync(string connectionString)
    {
        await using var context = CreateContext(connectionString, null);
        await context.Database.MigrateAsync();

        var firstTenant = Tenant.Create("Chat Tenant", $"chat-{Guid.CreateVersion7():N}");
        var secondTenant = Tenant.Create("Other Chat Tenant", $"other-chat-{Guid.CreateVersion7():N}");
        var owner = CreateUser("chat-owner@ayarla.test");
        var employeeUser = CreateUser("chat-employee@ayarla.test");
        var customer = CreateUser("chat-customer@ayarla.test");
        var otherCustomer = CreateUser("chat-other-customer@ayarla.test");
        var employee = Employee.Create(firstTenant.Id, employeeUser.Id, "Chat Operator");
        var firstBusiness = CreateBusiness(firstTenant.Id, owner.Id, "Chat Business");
        var secondBusiness = CreateBusiness(secondTenant.Id, owner.Id, "Other Chat Business");

        context.AddRange(
            firstTenant,
            secondTenant,
            owner,
            employeeUser,
            customer,
            otherCustomer,
            employee,
            firstBusiness,
            secondBusiness,
            UserRoleAssignment.Create(owner.Id, UserRole.BusinessOwner, firstTenant.Id),
            UserRoleAssignment.Create(owner.Id, UserRole.BusinessOwner, secondTenant.Id),
            UserRoleAssignment.Create(employeeUser.Id, UserRole.Employee, firstTenant.Id),
            UserRoleAssignment.Create(customer.Id, UserRole.Customer),
            UserRoleAssignment.Create(otherCustomer.Id, UserRole.Customer));
        await context.SaveChangesAsync();

        return new ChatScenario(
            firstTenant.Id,
            secondTenant.Id,
            firstBusiness.Id,
            owner.Id,
            employeeUser.Id,
            customer.Id,
            otherCustomer.Id);
    }

    private static Business CreateBusiness(Guid tenantId, Guid ownerId, string name) => new()
    {
        TenantId = tenantId,
        OwnerId = ownerId,
        VerificationStatus = Ayarla.Domain.Enums.BusinessVerificationStatus.Verified,
        Name = name,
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
        FirstName = "Chat",
        LastName = "User",
        Email = email,
        NormalizedEmail = email.ToUpperInvariant(),
        PasswordHash = "integration-test"
    };

    private static string CreateIsolatedDatabaseConnectionString(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString)
        {
            InitialCatalog = $"Ayarla_Phase4_Chat_{Guid.NewGuid():N}"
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

    private sealed record ChatScenario(
        Guid FirstTenantId,
        Guid SecondTenantId,
        Guid FirstBusinessId,
        Guid OwnerId,
        Guid EmployeeUserId,
        Guid CustomerId,
        Guid OtherCustomerId);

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

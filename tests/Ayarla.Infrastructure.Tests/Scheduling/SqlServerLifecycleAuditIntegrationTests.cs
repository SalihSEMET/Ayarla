using Ayarla.Application.DTOs.Appointment;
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
using EmployeeServiceEntity = Ayarla.Domain.Entities.Tenant.EmployeeService;

namespace Ayarla.Infrastructure.Tests.Scheduling;

public sealed class SqlServerLifecycleAuditIntegrationTests
{
    private const string ConnectionStringVariable = "AYARLA_TEST_SQLSERVER";
    private static readonly DateTimeOffset Now =
        new(2030, 1, 1, 9, 0, 0, TimeSpan.Zero);

    [SqlServerFact]
    public async Task Known_rejections_are_durable_audits_without_cross_tenant_disclosure()
    {
        var serverConnectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable)
            ?? throw new InvalidOperationException(
                $"{ConnectionStringVariable} was removed after test discovery.");
        var databaseConnectionString = CreateIsolatedDatabaseConnectionString(
            serverConnectionString);

        try
        {
            var scenario = await InitializeScenarioAsync(databaseConnectionString);

            await using (var context = CreateContext(
                             databaseConnectionString,
                             scenario.FirstTenantId))
            {
                var manager = CreateLifecycleManager(context);
                await Assert.ThrowsAsync<ForbiddenException>(() => manager.TransitionAsync(
                    scenario.OtherEmployeeUserId,
                    isOwner: false,
                    scenario.AssignmentMismatchAppointmentId,
                    new AppointmentLifecycleTransitionDto
                    {
                        Action = AppointmentLifecycleAction.Reject,
                        Reason = "private employee reason"
                    }));
            }

            await using (var context = CreateContext(
                             databaseConnectionString,
                             scenario.FirstTenantId))
            {
                var manager = CreateLifecycleManager(context);
                await Assert.ThrowsAsync<ConflictException>(() => manager.TransitionAsync(
                    scenario.OwnerUserId,
                    isOwner: true,
                    scenario.InvalidStateAppointmentId,
                    new AppointmentLifecycleTransitionDto
                    {
                        Action = AppointmentLifecycleAction.Approve
                    }));
            }

            await using (var context = CreateContext(
                             databaseConnectionString,
                             scenario.FirstTenantId))
            {
                var manager = CreateLifecycleManager(context);
                await Assert.ThrowsAsync<ConflictException>(() => manager.TransitionAsync(
                    scenario.OwnerUserId,
                    isOwner: true,
                    scenario.PolicyRejectedAppointmentId,
                    new AppointmentLifecycleTransitionDto
                    {
                        Action = AppointmentLifecycleAction.Cancel,
                        Reason = "private policy reason"
                    }));
            }

            await using (var context = CreateContext(
                             databaseConnectionString,
                             scenario.FirstTenantId))
            {
                var manager = CreateLifecycleManager(context);
                await Assert.ThrowsAsync<ConflictException>(() => manager.TransitionAsync(
                    scenario.OwnerUserId,
                    isOwner: true,
                    scenario.DomainRejectedAppointmentId,
                    new AppointmentLifecycleTransitionDto
                    {
                        Action = AppointmentLifecycleAction.Approve
                    }));
            }

            await using (var context = CreateContext(
                             databaseConnectionString,
                             scenario.FirstTenantId))
            {
                var manager = CreateLifecycleManager(context);
                await Assert.ThrowsAsync<ResourceNotFoundException>(() =>
                    manager.TransitionAsync(
                        scenario.OwnerUserId,
                        isOwner: true,
                        scenario.CrossTenantAppointmentId,
                        new AppointmentLifecycleTransitionDto
                        {
                            Action = AppointmentLifecycleAction.Approve
                        }));
                await Assert.ThrowsAsync<ResourceNotFoundException>(() =>
                    manager.TransitionAsync(
                        scenario.OwnerUserId,
                        isOwner: true,
                        Guid.CreateVersion7(),
                        new AppointmentLifecycleTransitionDto
                        {
                            Action = AppointmentLifecycleAction.Approve
                        }));
            }

            await AssertConcurrencyConflictAuditedAsync(
                databaseConnectionString,
                scenario);

            await using var verification = CreateContext(databaseConnectionString, null);
            var auditEvents = await verification.SecurityAuditEvents
                .IgnoreQueryFilters()
                .AsNoTracking()
                .OrderBy(auditEvent => auditEvent.ReasonCode)
                .ToListAsync();

            Assert.Equal(5, auditEvents.Count);
            Assert.Equal(
                [
                    "employee_assignment_mismatch",
                    "lifecycle_concurrency_conflict",
                    "lifecycle_domain_transition_rejected",
                    "lifecycle_policy_rejected",
                    "lifecycle_policy_rejected"
                ],
                auditEvents.Select(auditEvent => auditEvent.ReasonCode).ToArray());
            Assert.All(auditEvents, auditEvent =>
            {
                Assert.Equal(scenario.FirstTenantId, auditEvent.TenantId);
                Assert.Equal(
                    SecurityAuditEventType.AppointmentLifecycleTransitionRejected,
                    auditEvent.EventType);
                Assert.Equal("Appointment", auditEvent.TargetEntityType);
                Assert.Equal(Now.UtcDateTime, auditEvent.OccurredAtUtc);
                Assert.DoesNotContain(
                    "private",
                    auditEvent.Summary,
                    StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(
                    "private",
                    auditEvent.ReasonCode,
                    StringComparison.OrdinalIgnoreCase);
            });
            Assert.DoesNotContain(
                auditEvents,
                auditEvent => auditEvent.TargetEntityId == scenario.CrossTenantAppointmentId);

            var unchangedAppointmentIds = new[]
            {
                scenario.AssignmentMismatchAppointmentId,
                scenario.PolicyRejectedAppointmentId,
                scenario.DomainRejectedAppointmentId,
                scenario.InvalidStateAppointmentId
            };
            var unchangedAppointments = await verification.Appointments
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(appointment => unchangedAppointmentIds.Contains(appointment.Id))
                .ToListAsync();
            Assert.Equal(4, unchangedAppointments.Count);
            Assert.Equal(
                AppointmentStatus.Approved,
                Assert.Single(
                    unchangedAppointments,
                    appointment => appointment.Id == scenario.InvalidStateAppointmentId).Status);
            Assert.All(
                unchangedAppointments.Where(
                    appointment => appointment.Id != scenario.InvalidStateAppointmentId),
                appointment => Assert.Equal(AppointmentStatus.Pending, appointment.Status));
            var unchangedHistoryCount = await verification.AppointmentStatusHistories
                .IgnoreQueryFilters()
                .CountAsync(history => unchangedAppointmentIds.Contains(history.AppointmentId));
            Assert.Equal(5, unchangedHistoryCount);

            var concurrencyHistories = await verification.AppointmentStatusHistories
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(history =>
                    history.AppointmentId == scenario.ConcurrencyAppointmentId)
                .ToListAsync();
            Assert.Equal(2, concurrencyHistories.Count);
            Assert.Single(
                auditEvents,
                auditEvent =>
                    auditEvent.TargetEntityId == scenario.ConcurrencyAppointmentId &&
                    auditEvent.ReasonCode == "lifecycle_concurrency_conflict");
        }
        finally
        {
            await using var cleanup = CreateContext(databaseConnectionString, null);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    private static async Task AssertConcurrencyConflictAuditedAsync(
        string connectionString,
        LifecycleAuditScenario scenario)
    {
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
                scenario.OwnerUserId,
                scenario.ConcurrencyAppointmentId,
                new AppointmentLifecycleTransitionDto
                {
                    Action = AppointmentLifecycleAction.Approve
                }),
            TryTransitionAsync(
                rejectManager,
                scenario.OwnerUserId,
                scenario.ConcurrencyAppointmentId,
                new AppointmentLifecycleTransitionDto
                {
                    Action = AppointmentLifecycleAction.Reject,
                    Reason = "private concurrent reason"
                }));

        Assert.Single(outcomes, outcome => outcome is null);
        Assert.Single(outcomes, outcome => outcome is ConflictException);
    }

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

    private static async Task<LifecycleAuditScenario> InitializeScenarioAsync(
        string connectionString)
    {
        await using var context = CreateContext(connectionString, null);
        await context.Database.MigrateAsync();

        var firstTenant = Tenant.Create("First Audit Tenant", $"audit-one-{Guid.NewGuid():N}");
        var secondTenant = Tenant.Create("Second Audit Tenant", $"audit-two-{Guid.NewGuid():N}");
        var owner = CreateUser($"owner-{Guid.NewGuid():N}@ayarla.test");
        var assignedEmployeeUser = CreateUser(
            $"assigned-{Guid.NewGuid():N}@ayarla.test");
        var otherEmployeeUser = CreateUser($"other-{Guid.NewGuid():N}@ayarla.test");
        var secondEmployeeUser = CreateUser(
            $"second-employee-{Guid.NewGuid():N}@ayarla.test");
        var customer = CreateUser($"customer-{Guid.NewGuid():N}@ayarla.test");
        var assignedEmployee = Employee.Create(
            firstTenant.Id,
            assignedEmployeeUser.Id,
            "Assigned employee");
        var otherEmployee = Employee.Create(
            firstTenant.Id,
            otherEmployeeUser.Id,
            "Other employee");
        var secondEmployee = Employee.Create(
            secondTenant.Id,
            secondEmployeeUser.Id,
            "Second employee");
        var firstService = EmployeeServiceEntity.CreateApproved(
            firstTenant.Id,
            assignedEmployee.Id,
            "Audit service",
            30,
            0,
            100m);
        var secondService = EmployeeServiceEntity.CreateApproved(
            secondTenant.Id,
            secondEmployee.Id,
            "Cross-tenant service",
            30,
            0,
            100m);

        var assignmentMismatch = CreatePendingAppointment(
            firstTenant.Id,
            customer.Id,
            assignedEmployee.Id,
            firstService.Id,
            Now.UtcDateTime.AddDays(-1),
            Now.UtcDateTime.AddDays(1),
            Now.UtcDateTime.AddHours(12));
        var policyRejected = CreatePendingAppointment(
            firstTenant.Id,
            customer.Id,
            assignedEmployee.Id,
            firstService.Id,
            Now.UtcDateTime.AddDays(-1),
            Now.UtcDateTime.AddDays(1).AddHours(1),
            Now.UtcDateTime.AddHours(-1));
        var domainRejected = CreatePendingAppointment(
            firstTenant.Id,
            customer.Id,
            assignedEmployee.Id,
            firstService.Id,
            Now.UtcDateTime.AddHours(1),
            Now.UtcDateTime.AddHours(3),
            Now.UtcDateTime.AddHours(2));
        var invalidState = CreatePendingAppointment(
            firstTenant.Id,
            customer.Id,
            assignedEmployee.Id,
            firstService.Id,
            Now.UtcDateTime.AddDays(-1),
            Now.UtcDateTime.AddDays(1).AddHours(3),
            Now.UtcDateTime.AddHours(12));
        invalidState.TransitionTo(
            AppointmentLifecycleAction.Approve,
            AppointmentActorType.BusinessOwner,
            owner.Id,
            AppointmentStatusReason.Approved,
            reasonNote: null,
            Now.UtcDateTime.AddHours(-1));
        var concurrencyAppointment = CreatePendingAppointment(
            firstTenant.Id,
            customer.Id,
            assignedEmployee.Id,
            firstService.Id,
            Now.UtcDateTime.AddDays(-1),
            Now.UtcDateTime.AddDays(1).AddHours(2),
            Now.UtcDateTime.AddHours(12));
        var crossTenantAppointment = CreatePendingAppointment(
            secondTenant.Id,
            customer.Id,
            secondEmployee.Id,
            secondService.Id,
            Now.UtcDateTime.AddDays(-1),
            Now.UtcDateTime.AddDays(1),
            Now.UtcDateTime.AddHours(12));

        context.AddRange(
            firstTenant,
            secondTenant,
            owner,
            new Business
            {
                TenantId = firstTenant.Id, OwnerId = owner.Id, Name = firstTenant.Name,
                Category = "Berber", CategoryId = "barber", TimeZoneId = "Europe/Istanbul",
                Location = new NetTopologySuite.Geometries.Point(0, 0) { SRID = 4326 }
            },
            new Business
            {
                TenantId = secondTenant.Id, OwnerId = owner.Id, Name = secondTenant.Name,
                Category = "Berber", CategoryId = "barber", TimeZoneId = "Europe/Istanbul",
                Location = new NetTopologySuite.Geometries.Point(0, 0) { SRID = 4326 }
            },
            assignedEmployeeUser,
            otherEmployeeUser,
            secondEmployeeUser,
            customer,
            UserRoleAssignment.Create(owner.Id, UserRole.BusinessOwner, firstTenant.Id),
            UserRoleAssignment.Create(
                assignedEmployeeUser.Id,
                UserRole.Employee,
                firstTenant.Id),
            UserRoleAssignment.Create(
                otherEmployeeUser.Id,
                UserRole.Employee,
                firstTenant.Id),
            UserRoleAssignment.Create(
                secondEmployeeUser.Id,
                UserRole.Employee,
                secondTenant.Id),
            UserRoleAssignment.Create(customer.Id, UserRole.Customer),
            assignedEmployee,
            otherEmployee,
            secondEmployee,
            firstService,
            secondService,
            assignmentMismatch,
            policyRejected,
            domainRejected,
            invalidState,
            concurrencyAppointment,
            crossTenantAppointment);
        await context.SaveChangesAsync();

        return new LifecycleAuditScenario(
            firstTenant.Id,
            owner.Id,
            otherEmployeeUser.Id,
            assignmentMismatch.Id,
            policyRejected.Id,
            domainRejected.Id,
            invalidState.Id,
            concurrencyAppointment.Id,
            crossTenantAppointment.Id);
    }

    private static Appointment CreatePendingAppointment(
        Guid tenantId,
        Guid customerId,
        Guid employeeId,
        Guid serviceId,
        DateTime createdAtUtc,
        DateTime startAtUtc,
        DateTime approvalDeadlineAtUtc) =>
        Appointment.Create(
            tenantId,
            customerId,
            employeeId,
            serviceId,
            startAtUtc,
            startAtUtc.AddMinutes(30),
            startAtUtc.AddMinutes(30),
            100m,
            customerNote: null,
            createdAtUtc,
            approvalDeadlineAtUtc);

    private static AppointmentLifecycleManager CreateLifecycleManager(
        AppDbContext context) => new(
        context,
        new AppointmentLifecycleOptions(),
        new AppointmentNoShowOptions(),
        new NoOpReminderScheduleService(),
        new NoOpPushNotificationGateway(),
        new SecurityAuditWriter(context),
        new FixedTimeProvider(Now),
        NullLogger<AppointmentLifecycleManager>.Instance);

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
            InitialCatalog = $"Ayarla_LifecycleAudit_{Guid.NewGuid():N}"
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

    private sealed record LifecycleAuditScenario(
        Guid FirstTenantId,
        Guid OwnerUserId,
        Guid OtherEmployeeUserId,
        Guid AssignmentMismatchAppointmentId,
        Guid PolicyRejectedAppointmentId,
        Guid DomainRejectedAppointmentId,
        Guid InvalidStateAppointmentId,
        Guid ConcurrencyAppointmentId,
        Guid CrossTenantAppointmentId);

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

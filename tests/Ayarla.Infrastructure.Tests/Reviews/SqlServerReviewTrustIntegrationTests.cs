using System.Collections.Concurrent;
using System.Data.Common;
using Ayarla.Application.DTOs.Appointment;
using Ayarla.Application.DTOs.Review;
using Ayarla.Application.Exceptions;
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

namespace Ayarla.Infrastructure.Tests.Reviews;

public sealed class SqlServerReviewTrustIntegrationTests
{
    private const string ConnectionStringVariable = "AYARLA_TEST_SQLSERVER";
    private static readonly DateTimeOffset Now =
        new(2030, 1, 2, 12, 0, 0, TimeSpan.Zero);

    [SqlServerFact]
    public async Task Same_tenant_staff_reviews_are_audited_but_other_tenant_customers_are_allowed()
    {
        var serverConnectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable)
            ?? throw new InvalidOperationException(
                $"{ConnectionStringVariable} was removed after test discovery.");
        var databaseConnectionString = CreateIsolatedDatabaseConnectionString(
            serverConnectionString);

        try
        {
            var scenario = await InitializeScenarioAsync(databaseConnectionString);

            await AssertPrivilegedReviewRejectedAsync(
                databaseConnectionString,
                scenario.OwnerUserId,
                scenario.FirstBusinessId,
                scenario.OwnerAppointmentId,
                expectedAuditCount: 1);
            await AssertPrivilegedReviewRejectedAsync(
                databaseConnectionString,
                scenario.EmployeeUserId,
                scenario.FirstBusinessId,
                scenario.EmployeeAppointmentId,
                expectedAuditCount: 2);

            await using (var reviewContext = CreateContext(databaseConnectionString, null))
            {
                var reviewManager = CreateReviewManager(reviewContext);
                Assert.True(await reviewManager.CreateReviewAsync(
                    scenario.OwnerUserId,
                    new CreateReviewDto
                    {
                        BusinessId = scenario.SecondBusinessId,
                        AppointmentId = scenario.CrossTenantAppointmentId,
                        Rating = 5,
                        Comment = "A genuine cross-tenant customer review."
                    }));
            }

            await using var verification = CreateContext(databaseConnectionString, null);
            var firstBusiness = await verification.Businesses
                .IgnoreQueryFilters()
                .AsNoTracking()
                .SingleAsync(business => business.Id == scenario.FirstBusinessId);
            var secondBusiness = await verification.Businesses
                .IgnoreQueryFilters()
                .AsNoTracking()
                .SingleAsync(business => business.Id == scenario.SecondBusinessId);
            var reviews = await verification.Reviews
                .IgnoreQueryFilters()
                .AsNoTracking()
                .ToListAsync();
            var auditEvents = await verification.SecurityAuditEvents
                .IgnoreQueryFilters()
                .AsNoTracking()
                .OrderBy(auditEvent => auditEvent.OccurredAtUtc)
                .ToListAsync();
            var actorHasActiveStaffRoleOnlyInOtherTenant = await verification
                .UserRoleAssignments
                .IgnoreQueryFilters()
                .AnyAsync(assignment =>
                    assignment.IsActive &&
                    assignment.UserId == scenario.OwnerUserId &&
                    assignment.TenantId == scenario.FirstTenantId &&
                    (assignment.Role == UserRole.BusinessOwner ||
                     assignment.Role == UserRole.Employee));
            var actorHasStaffRoleInReviewedTenant = await verification.UserRoleAssignments
                .IgnoreQueryFilters()
                .AnyAsync(assignment =>
                    assignment.IsActive &&
                    assignment.UserId == scenario.OwnerUserId &&
                    assignment.TenantId == scenario.SecondTenantId &&
                    (assignment.Role == UserRole.BusinessOwner ||
                     assignment.Role == UserRole.Employee));

            Assert.True(actorHasActiveStaffRoleOnlyInOtherTenant);
            Assert.False(actorHasStaffRoleInReviewedTenant);
            Assert.Equal(0, firstBusiness.ReviewCount);
            Assert.Equal(0, firstBusiness.AverageRating);
            Assert.Equal(1, secondBusiness.ReviewCount);
            Assert.Equal(5, secondBusiness.AverageRating);
            Assert.Equal(
                scenario.CrossTenantAppointmentId,
                Assert.Single(reviews).AppointmentId);
            Assert.Equal(2, auditEvents.Count);
            Assert.DoesNotContain(
                auditEvents,
                auditEvent => auditEvent.TargetEntityId == scenario.CrossTenantAppointmentId);
        }
        finally
        {
            await using var cleanup = CreateContext(databaseConnectionString, null);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    [SqlServerFact]
    public async Task Review_and_booking_share_customer_then_business_lock_order()
    {
        var serverConnectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable)
            ?? throw new InvalidOperationException(
                $"{ConnectionStringVariable} was removed after test discovery.");
        var databaseConnectionString = CreateIsolatedDatabaseConnectionString(
            serverConnectionString);

        try
        {
            var scenario = await InitializeScenarioAsync(databaseConnectionString);
            var reviewCommands = new LockOrderRecordingInterceptor();
            await using var reviewContext = CreateContext(
                databaseConnectionString,
                tenantId: null,
                interceptor: reviewCommands);
            await using var bookingContext = CreateContext(databaseConnectionString, null);
            var reviewManager = CreateReviewManager(reviewContext);
            var bookingManager = new AppointmentManager(
                bookingContext,
                new FixedTimeProvider(Now),
                new AppointmentLifecycleOptions());
            var startGate = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously);

            var reviewTask = RunAfterAsync(
                startGate.Task,
                () => reviewManager.CreateReviewAsync(
                    scenario.OwnerUserId,
                    new CreateReviewDto
                    {
                        BusinessId = scenario.SecondBusinessId,
                        AppointmentId = scenario.CrossTenantAppointmentId,
                        Rating = 5,
                        Comment = "A lock-order regression review."
                    }));
            var bookingTask = RunAfterAsync(
                startGate.Task,
                () => bookingManager.CreateAppointmentAsync(
                    scenario.OwnerUserId,
                    new CreateAppointmentDto
                    {
                        BookingRequestId = Guid.CreateVersion7(),
                        BusinessId = scenario.SecondBusinessId,
                        EmployeeId = scenario.SecondEmployeeId,
                        EmployeeServiceId = scenario.SecondServiceId,
                        StartAt = new DateTimeOffset(
                            2030,
                            1,
                            3,
                            7,
                            0,
                            0,
                            TimeSpan.Zero)
                    }));

            startGate.SetResult();
            await Task.WhenAll((Task)reviewTask, bookingTask)
                .WaitAsync(TimeSpan.FromSeconds(30));

            Assert.True(await reviewTask);
            Assert.NotEqual(Guid.Empty, await bookingTask);
            Assert.Equal(
                ["Customer", "Business"],
                reviewCommands.LockTargets.Take(2).ToArray());
        }
        finally
        {
            await using var cleanup = CreateContext(databaseConnectionString, null);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    private static async Task AssertPrivilegedReviewRejectedAsync(
        string connectionString,
        Guid actorUserId,
        Guid businessId,
        Guid appointmentId,
        int expectedAuditCount)
    {
        const string sensitiveComment = "private-secret-comment";
        await using (var reviewContext = CreateContext(connectionString, null))
        {
            var reviewManager = CreateReviewManager(reviewContext);
            await Assert.ThrowsAsync<ForbiddenException>(() =>
                reviewManager.CreateReviewAsync(actorUserId, new CreateReviewDto
                {
                    BusinessId = businessId,
                    AppointmentId = appointmentId,
                    Rating = 5,
                    Comment = sensitiveComment
                }));
        }

        await using var verification = CreateContext(connectionString, null);
        var auditEvents = await verification.SecurityAuditEvents
            .IgnoreQueryFilters()
            .AsNoTracking()
            .OrderBy(auditEvent => auditEvent.OccurredAtUtc)
            .ThenBy(auditEvent => auditEvent.Id)
            .ToListAsync();
        var business = await verification.Businesses
            .IgnoreQueryFilters()
            .AsNoTracking()
            .SingleAsync(item => item.Id == businessId);

        Assert.Equal(expectedAuditCount, auditEvents.Count);
        var auditEvent = Assert.Single(
            auditEvents,
            item => item.TargetEntityId == appointmentId);
        Assert.Equal(
            SecurityAuditEventType.ReviewRejectedForPrivilegedTenantActor,
            auditEvent.EventType);
        Assert.Equal(actorUserId, auditEvent.ActorUserId);
        Assert.Equal("Appointment", auditEvent.TargetEntityType);
        Assert.Equal("privileged_tenant_actor", auditEvent.ReasonCode);
        Assert.Equal(Now.UtcDateTime, auditEvent.OccurredAtUtc);
        Assert.DoesNotContain(
            sensitiveComment,
            auditEvent.Summary,
            StringComparison.OrdinalIgnoreCase);
        Assert.Empty(await verification.Reviews.IgnoreQueryFilters().ToListAsync());
        Assert.Equal(0, business.ReviewCount);
        Assert.Equal(0, business.AverageRating);
    }

    private static ReviewManager CreateReviewManager(AppDbContext context) =>
        new(
            context,
            new FixedTimeProvider(Now),
            new SecurityAuditWriter(context));

    private static async Task<ReviewTrustScenario> InitializeScenarioAsync(
        string connectionString)
    {
        await using var context = CreateContext(connectionString, null);
        await context.Database.MigrateAsync();

        var firstTenant = Tenant.Create("First Review Tenant", $"review-one-{Guid.NewGuid():N}");
        var secondTenant = Tenant.Create("Second Review Tenant", $"review-two-{Guid.NewGuid():N}");
        var owner = CreateUser($"owner-{Guid.NewGuid():N}@ayarla.test");
        var employeeUser = CreateUser($"employee-{Guid.NewGuid():N}@ayarla.test");
        var secondOwner = CreateUser($"second-owner-{Guid.NewGuid():N}@ayarla.test");
        var secondEmployeeUser = CreateUser(
            $"second-employee-{Guid.NewGuid():N}@ayarla.test");
        var firstEmployee = Employee.Create(firstTenant.Id, employeeUser.Id, "Stylist");
        var secondEmployee = Employee.Create(secondTenant.Id, secondEmployeeUser.Id, "Barber");
        var firstService = EmployeeServiceEntity.CreateApproved(
            firstTenant.Id,
            firstEmployee.Id,
            "Styling",
            30,
            0,
            400m);
        var secondService = EmployeeServiceEntity.CreateApproved(
            secondTenant.Id,
            secondEmployee.Id,
            "Haircut",
            30,
            0,
            500m);
        var firstBusiness = CreateBusiness(firstTenant.Id, owner.Id, "First Review Business");
        var secondBusiness = CreateBusiness(
            secondTenant.Id,
            secondOwner.Id,
            "Second Review Business");
        var secondBusinessHours = BusinessOpeningHour.CreateOpen(
            secondBusiness.Id,
            DayOfWeek.Thursday,
            new TimeOnly(9, 0),
            new TimeOnly(13, 0));
        var secondEmployeeSchedule = EmployeeSchedule.Create(
            secondTenant.Id,
            secondEmployee.Id,
            new DateOnly(2030, 1, 3),
            new TimeOnly(10, 0),
            new TimeOnly(12, 0));
        var ownerAppointment = CreateCompletedAppointment(
            firstTenant.Id,
            owner.Id,
            firstEmployee,
            firstService,
            owner.Id,
            employeeUser.Id,
            minuteOffset: 0);
        var employeeAppointment = CreateCompletedAppointment(
            firstTenant.Id,
            employeeUser.Id,
            firstEmployee,
            firstService,
            owner.Id,
            employeeUser.Id,
            minuteOffset: 45);
        var crossTenantAppointment = CreateCompletedAppointment(
            secondTenant.Id,
            owner.Id,
            secondEmployee,
            secondService,
            secondOwner.Id,
            secondEmployeeUser.Id,
            minuteOffset: 90);

        context.AddRange(
            firstTenant,
            secondTenant,
            owner,
            employeeUser,
            secondOwner,
            secondEmployeeUser,
            UserRoleAssignment.Create(owner.Id, UserRole.Customer),
            UserRoleAssignment.Create(owner.Id, UserRole.BusinessOwner, firstTenant.Id),
            UserRoleAssignment.Create(employeeUser.Id, UserRole.Customer),
            UserRoleAssignment.Create(employeeUser.Id, UserRole.Employee, firstTenant.Id),
            UserRoleAssignment.Create(secondOwner.Id, UserRole.BusinessOwner, secondTenant.Id),
            UserRoleAssignment.Create(
                secondEmployeeUser.Id,
                UserRole.Employee,
                secondTenant.Id),
            firstBusiness,
            secondBusiness,
            secondBusinessHours,
            firstEmployee,
            secondEmployee,
            secondEmployeeSchedule,
            firstService,
            secondService,
            ownerAppointment,
            employeeAppointment,
            crossTenantAppointment);
        await context.SaveChangesAsync();

        return new ReviewTrustScenario(
            firstTenant.Id,
            secondTenant.Id,
            owner.Id,
            employeeUser.Id,
            firstBusiness.Id,
            secondBusiness.Id,
            secondEmployee.Id,
            secondService.Id,
            ownerAppointment.Id,
            employeeAppointment.Id,
            crossTenantAppointment.Id);
    }

    private static Appointment CreateCompletedAppointment(
        Guid tenantId,
        Guid customerId,
        Employee employee,
        EmployeeServiceEntity service,
        Guid ownerUserId,
        Guid employeeUserId,
        int minuteOffset)
    {
        var createdAtUtc = Now.UtcDateTime.AddDays(-2);
        var startAtUtc = Now.UtcDateTime.AddHours(-4).AddMinutes(minuteOffset);
        var endAtUtc = startAtUtc.AddMinutes(30);
        var appointment = Appointment.Create(
            tenantId,
            customerId,
            employee.Id,
            service.Id,
            startAtUtc,
            endAtUtc,
            endAtUtc,
            service.Price!.Value,
            customerNote: null,
            createdAtUtc,
            createdAtUtc.AddHours(12));
        appointment.TransitionTo(
            AppointmentLifecycleAction.Approve,
            AppointmentActorType.BusinessOwner,
            ownerUserId,
            AppointmentStatusReason.Approved,
            reasonNote: null,
            createdAtUtc.AddHours(1));
        appointment.TransitionTo(
            AppointmentLifecycleAction.CheckIn,
            AppointmentActorType.Employee,
            employeeUserId,
            AppointmentStatusReason.CheckedIn,
            reasonNote: null,
            startAtUtc);
        appointment.TransitionTo(
            AppointmentLifecycleAction.StartService,
            AppointmentActorType.Employee,
            employeeUserId,
            AppointmentStatusReason.ServiceStarted,
            reasonNote: null,
            startAtUtc);
        appointment.TransitionTo(
            AppointmentLifecycleAction.Complete,
            AppointmentActorType.Employee,
            employeeUserId,
            AppointmentStatusReason.ServiceCompleted,
            reasonNote: null,
            endAtUtc);
        return appointment;
    }

    private static Business CreateBusiness(Guid tenantId, Guid ownerId, string name) => new()
    {
        TenantId = tenantId,
        OwnerId = ownerId,
        VerificationStatus = Ayarla.Domain.Enums.BusinessVerificationStatus.Verified,
        Name = name,
        Category = "Salon",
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
            InitialCatalog = $"Ayarla_ReviewTrust_{Guid.NewGuid():N}"
        };
        return builder.ConnectionString;
    }

    private static AppDbContext CreateContext(
        string connectionString,
        Guid? tenantId,
        IInterceptor? interceptor = null)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(connectionString, sqlServer => sqlServer.UseNetTopologySuite());
        if (interceptor is not null)
        {
            options.AddInterceptors(interceptor);
        }

        return new AppDbContext(options.Options, new TestTenantService(tenantId));
    }

    private sealed record ReviewTrustScenario(
        Guid FirstTenantId,
        Guid SecondTenantId,
        Guid OwnerUserId,
        Guid EmployeeUserId,
        Guid FirstBusinessId,
        Guid SecondBusinessId,
        Guid SecondEmployeeId,
        Guid SecondServiceId,
        Guid OwnerAppointmentId,
        Guid EmployeeAppointmentId,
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

    private sealed class LockOrderRecordingInterceptor : DbCommandInterceptor
    {
        public ConcurrentQueue<string> LockTargets { get; } = new();

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            RecordLockTarget(command.CommandText);
            return base.NonQueryExecutingAsync(
                command,
                eventData,
                result,
                cancellationToken);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            RecordLockTarget(command.CommandText);
            return base.ReaderExecutingAsync(
                command,
                eventData,
                result,
                cancellationToken);
        }

        private void RecordLockTarget(string commandText)
        {
            if (!commandText.StartsWith("UPDATE", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (commandText.Contains("[dbo].[Users]", StringComparison.Ordinal))
            {
                LockTargets.Enqueue("Customer");
            }
            else if (commandText.Contains("[dbo].[Businesses]", StringComparison.Ordinal))
            {
                LockTargets.Enqueue("Business");
            }
        }
    }

    private static async Task<T> RunAfterAsync<T>(Task startGate, Func<Task<T>> operation)
    {
        await startGate;
        return await operation();
    }
}

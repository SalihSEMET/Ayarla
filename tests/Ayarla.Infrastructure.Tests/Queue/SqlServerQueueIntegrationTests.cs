using Ayarla.Application.DTOs.Queue;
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
            Assert.Single(outcomes, item => item.Error is ConflictException);

            var firstCustomerId = outcomes.Single(item => item.Entry?.QueueNumber == 1).CustomerId;
            var otherCustomerId = outcomes.Single(item => item.Entry?.QueueNumber == 2).CustomerId;
            await using (var ownershipContext = CreateContext(connectionString, null))
            {
                var manager = new QueueManager(ownershipContext, new FixedTimeProvider(Now));
                await Assert.ThrowsAsync<ForbiddenException>(() =>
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
                Assert.NotNull(await manager.GetPolicyAsync(
                    scenario.EmployeeUserId,
                    scenario.ServiceId,
                    isOwner: false));
                await Assert.ThrowsAsync<ForbiddenException>(() =>
                    manager.GetPolicyAsync(
                        scenario.EmployeeUserId,
                        scenario.OtherServiceId,
                        isOwner: false));
                Assert.NotNull(await manager.GetPolicyAsync(
                    scenario.OwnerId,
                    scenario.OtherServiceId,
                    isOwner: true));

                var called = await manager.CallNextAsync(
                    scenario.EmployeeUserId,
                    scenario.ServiceId,
                    isOwner: false);
                Assert.Equal(2, called.QueueNumber);
                Assert.True(called.CanStart);
                await Assert.ThrowsAsync<ForbiddenException>(() =>
                    manager.CallNextAsync(
                        scenario.EmployeeUserId,
                        scenario.OtherServiceId,
                        isOwner: false));
                await Assert.ThrowsAsync<ConflictException>(() =>
                    manager.CallNextAsync(
                        scenario.OwnerId,
                        scenario.ServiceId,
                        isOwner: true));

                var serving = await manager.StartServiceAsync(
                    scenario.OwnerId,
                    called.Id,
                    isOwner: true);
                Assert.True(serving.CanComplete);
                var completed = await manager.CompleteServiceAsync(
                    scenario.OwnerId,
                    serving.Id,
                    isOwner: true);
                Assert.False(completed.CanComplete);

                var next = await manager.CallNextAsync(
                    scenario.OwnerId,
                    scenario.ServiceId,
                    isOwner: true);
                Assert.Equal(3, next.QueueNumber);
                Assert.Equal(2, pushNotifications.Notifications.Count);
                Assert.All(
                    pushNotifications.Notifications,
                    notification => Assert.Equal("queue-called", notification.Data["type"]));
                var staffEntries = await manager.GetStaffEntriesAsync(
                    scenario.OwnerId,
                    new DateOnly(2030, 1, 2),
                    isOwner: true);
                Assert.Equal(3, staffEntries.Count);
                var employeeEntries = await manager.GetStaffEntriesAsync(
                    scenario.EmployeeUserId,
                    new DateOnly(2030, 1, 2),
                    isOwner: false);
                Assert.Equal(3, employeeEntries.Count);
                Assert.All(
                    employeeEntries,
                    entry => Assert.Equal(scenario.EmployeeId, entry.EmployeeId));
                Assert.Empty(await manager.GetStaffEntriesAsync(
                    scenario.OtherEmployeeUserId,
                    new DateOnly(2030, 1, 2),
                    isOwner: false));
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

    [SqlServerFact]
    public async Task Availability_and_join_share_business_hours_and_employee_schedule_guards()
    {
        await WithScenarioAsync(async (connectionString, scenario) =>
        {
            await using (var configuration = CreateContext(connectionString, scenario.TenantId))
            {
                var hours = await configuration.BusinessOpeningHours.SingleAsync(item =>
                    item.BusinessId == scenario.BusinessId && item.DayOfWeek == DayOfWeek.Wednesday);
                hours.ConfigureClosed(Now.UtcDateTime);
                await configuration.SaveChangesAsync();
            }

            await using (var closed = CreateContext(connectionString, null))
            {
                var manager = new QueueManager(closed, new FixedTimeProvider(Now));
                var availability = await manager.GetAvailabilityAsync(scenario.BusinessId, scenario.ServiceId);
                Assert.True(availability.IsEnabled);
                Assert.False(availability.CanJoin);
                Assert.Equal("business-closed", availability.UnavailableReason);
                await Assert.ThrowsAsync<ConflictException>(() => manager.JoinAsync(
                    scenario.CustomerIds[0], JoinRequest(scenario)));
            }

            await using (var configuration = CreateContext(connectionString, scenario.TenantId))
            {
                var hours = await configuration.BusinessOpeningHours.SingleAsync(item =>
                    item.BusinessId == scenario.BusinessId && item.DayOfWeek == DayOfWeek.Wednesday);
                hours.ConfigureOpen(new TimeOnly(9, 0), new TimeOnly(18, 0), Now.UtcDateTime);
                var schedule = await configuration.EmployeeSchedules.SingleAsync(item =>
                    item.EmployeeId == scenario.EmployeeId);
                schedule.Update(schedule.WorkDate, new TimeOnly(12, 0), new TimeOnly(18, 0), null, Now.UtcDateTime);
                await configuration.SaveChangesAsync();
            }

            await using var unavailable = CreateContext(connectionString, null);
            var unavailableManager = new QueueManager(unavailable, new FixedTimeProvider(Now));
            var result = await unavailableManager.GetAvailabilityAsync(scenario.BusinessId, scenario.ServiceId);
            Assert.False(result.CanJoin);
            Assert.Equal("employee-unavailable", result.UnavailableReason);
            await Assert.ThrowsAsync<ConflictException>(() => unavailableManager.JoinAsync(
                scenario.CustomerIds[0], JoinRequest(scenario)));
        });
    }

    [SqlServerFact]
    public async Task Period_boundary_expires_morning_entries_and_admits_afternoon_entries()
    {
        await WithScenarioAsync(async (connectionString, scenario) =>
        {
            await using (var configuration = CreateContext(connectionString, scenario.TenantId))
            {
                var policy = await configuration.EmployeeQueuePolicies.SingleAsync(item =>
                    item.EmployeeServiceId == scenario.ServiceId);
                policy.ConfigureSplitDay(2, 2, new TimeOnly(12, 0));
                await configuration.SaveChangesAsync();
            }

            Guid morningId;
            await using (var morning = CreateContext(connectionString, null))
            {
                var manager = new QueueManager(morning, new FixedTimeProvider(Now));
                var availability = await manager.GetAvailabilityAsync(scenario.BusinessId, scenario.ServiceId);
                Assert.True(availability.CanJoin);
                Assert.Equal(QueuePeriod.Morning, availability.Period);
                Assert.Equal(Now.AddHours(1), availability.WindowEndsAtUtc);
                var entry = await manager.JoinAsync(scenario.CustomerIds[0], JoinRequest(scenario));
                morningId = entry.Id;
                Assert.Equal(availability.WindowEndsAtUtc, entry.WindowEndsAtUtc);
            }

            await using var afternoon = CreateContext(connectionString, null);
            var afternoonManager = new QueueManager(afternoon, new FixedTimeProvider(Now.AddHours(1)));
            var nextPeriod = await afternoonManager.GetAvailabilityAsync(scenario.BusinessId, scenario.ServiceId);
            Assert.True(nextPeriod.CanJoin);
            Assert.Equal(QueuePeriod.Afternoon, nextPeriod.Period);
            Assert.Equal(2, nextPeriod.RemainingCapacity);
            var replacement = await afternoonManager.JoinAsync(scenario.CustomerIds[0], JoinRequest(scenario));
            Assert.Equal(QueuePeriod.Afternoon, replacement.Period);
            Assert.Equal(2, replacement.QueueNumber);
            var previous = Assert.Single(await afternoonManager.GetCustomerEntriesAsync(
                scenario.CustomerIds[0]), item => item.Id == morningId);
            Assert.Equal(QueueEntryStatus.Expired, previous.Status);
            Assert.NotNull(previous.ExpiredAtUtc);
            Assert.False(previous.CanCancel);
        });
    }

    [SqlServerFact]
    public async Task Recall_restarts_deadline_and_return_moves_customer_behind_waiting_entries()
    {
        await WithScenarioAsync(async (connectionString, scenario) =>
        {
            await JoinCustomerAsync(connectionString, scenario, scenario.CustomerIds[0]);
            await JoinCustomerAsync(connectionString, scenario, scenario.CustomerIds[1]);

            Guid calledId;
            await using (var staff = CreateContext(connectionString, scenario.TenantId))
            {
                var manager = new QueueManager(staff, new FixedTimeProvider(Now));
                var called = await manager.CallNextAsync(scenario.OwnerId, scenario.ServiceId, true);
                calledId = called.Id;
                Assert.True(called.CanRecall);
                Assert.True(called.CanMarkNoShow);
                Assert.True(called.CanReturnToQueue);
                Assert.Equal(Now.AddMinutes(5), called.CalledExpiresAtUtc);
                await Assert.ThrowsAsync<ForbiddenException>(() => manager.RecallAsync(
                    scenario.OtherEmployeeUserId, called.Id, false));
                await Assert.ThrowsAsync<ForbiddenException>(() => manager.ReturnToQueueAsync(
                    scenario.CustomerIds[0], called.Id, true));
            }

            await using (var staff = CreateContext(connectionString, scenario.TenantId))
            {
                var push = new RecordingPushNotificationGateway();
                var manager = new QueueManager(staff, new FixedTimeProvider(Now.AddMinutes(1)), push);
                var recalled = await manager.RecallAsync(scenario.OwnerId, calledId, true);
                Assert.Equal(Now.AddMinutes(6), recalled.CalledExpiresAtUtc);
                Assert.Single(push.Notifications);
                var returned = await manager.ReturnToQueueAsync(scenario.OwnerId, calledId, true);
                Assert.Equal(QueueEntryStatus.Waiting, returned.Status);
                Assert.Null(returned.CalledAtUtc);
                Assert.Null(returned.CalledExpiresAtUtc);
                var next = await manager.CallNextAsync(scenario.OwnerId, scenario.ServiceId, true);
                Assert.Equal(2, next.QueueNumber);
                var missed = await manager.MarkNoShowAsync(scenario.OwnerId, next.Id, true);
                Assert.Equal(QueueEntryStatus.NoShow, missed.Status);
                Assert.NotNull(missed.NoShowAtUtc);
                Assert.False(missed.CanStart);
                var recalledFirst = await manager.CallNextAsync(scenario.OwnerId, scenario.ServiceId, true);
                Assert.Equal(calledId, recalledFirst.Id);
            }
        });
    }

    [SqlServerFact]
    public async Task Concurrent_call_next_serializes_and_timeout_unblocks_the_employee()
    {
        await WithScenarioAsync(async (connectionString, scenario) =>
        {
            await JoinCustomerAsync(connectionString, scenario, scenario.CustomerIds[0]);
            await JoinCustomerAsync(connectionString, scenario, scenario.CustomerIds[1]);
            var outcomes = await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
            {
                await using var staff = CreateContext(connectionString, scenario.TenantId);
                try
                {
                    var entry = await new QueueManager(staff, new FixedTimeProvider(Now))
                        .CallNextAsync(scenario.OwnerId, scenario.ServiceId, true);
                    return (Entry: entry, Error: (Exception?)null);
                }
                catch (Exception exception)
                {
                    return (Entry: (StaffQueueEntryDto?)null, Error: exception);
                }
            }));
            var first = Assert.Single(outcomes, item => item.Entry is not null).Entry!;
            Assert.IsType<ConflictException>(Assert.Single(outcomes, item => item.Error is not null).Error);
            Assert.Equal(1, first.QueueNumber);

            await using var timedOut = CreateContext(connectionString, scenario.TenantId);
            var manager = new QueueManager(timedOut, new FixedTimeProvider(Now.AddMinutes(5)));
            await Assert.ThrowsAsync<ConflictException>(() => manager.StartServiceAsync(
                scenario.OwnerId, first.Id, true));
            var next = await manager.CallNextAsync(scenario.OwnerId, scenario.ServiceId, true);
            Assert.Equal(2, next.QueueNumber);
            var previous = await timedOut.QueueEntries.SingleAsync(item => item.Id == first.Id);
            Assert.Equal(QueueEntryStatus.NoShow, previous.Status);
        });
    }

    [SqlServerFact]
    public async Task Serving_blocks_other_services_and_wait_estimate_subtracts_elapsed_time()
    {
        await WithScenarioAsync(async (connectionString, scenario) =>
        {
            await JoinCustomerAsync(connectionString, scenario, scenario.CustomerIds[0]);
            await using (var customer = CreateContext(connectionString, null))
            {
                await new QueueManager(customer, new FixedTimeProvider(Now)).JoinAsync(
                    scenario.CustomerIds[1], JoinRequest(scenario, scenario.SecondServiceId));
            }
            await using (var staff = CreateContext(connectionString, scenario.TenantId))
            {
                var manager = new QueueManager(staff, new FixedTimeProvider(Now));
                var called = await manager.CallNextAsync(scenario.OwnerId, scenario.ServiceId, true);
                await manager.StartServiceAsync(scenario.OwnerId, called.Id, true);
            }

            await using (var customer = CreateContext(connectionString, null))
            {
                var manager = new QueueManager(customer, new FixedTimeProvider(Now.AddMinutes(10)));
                var availability = await manager.GetAvailabilityAsync(scenario.BusinessId, scenario.SecondServiceId);
                Assert.Equal(35, availability.EstimatedWaitMinutes);
                var entry = Assert.Single(await manager.GetCustomerEntriesAsync(scenario.CustomerIds[1]));
                Assert.Equal(20, entry.EstimatedWaitMinutes);
            }
            await using var staffAfter = CreateContext(connectionString, scenario.TenantId);
            await Assert.ThrowsAsync<ConflictException>(() => new QueueManager(
                staffAfter, new FixedTimeProvider(Now.AddMinutes(10)))
                .CallNextAsync(scenario.OwnerId, scenario.SecondServiceId, true));
        });
    }

    [SqlServerFact]
    public async Task Worker_expires_waiting_entries_but_preserves_running_service_after_closing()
    {
        await WithScenarioAsync(async (connectionString, scenario) =>
        {
            await JoinCustomerAsync(connectionString, scenario, scenario.CustomerIds[0]);
            await JoinCustomerAsync(connectionString, scenario, scenario.CustomerIds[1]);
            Guid servingId;
            await using (var staff = CreateContext(connectionString, scenario.TenantId))
            {
                var manager = new QueueManager(staff, new FixedTimeProvider(Now));
                var called = await manager.CallNextAsync(scenario.OwnerId, scenario.ServiceId, true);
                servingId = (await manager.StartServiceAsync(scenario.OwnerId, called.Id, true)).Id;
            }

            var closing = Now.AddHours(7);
            await using (var workerContext = CreateContext(connectionString, null))
            {
                var worker = new QueueLifecycleService(workerContext,
                    new FixedTimeProvider(closing), new QueueLifecycleOptions());
                Assert.Equal(1, await worker.ReconcileAsync());
                Assert.Equal(0, await worker.ReconcileAsync());
            }
            await using (var history = CreateContext(connectionString, null))
            {
                var manager = new QueueManager(history, new FixedTimeProvider(closing));
                var waiting = Assert.Single(await manager.GetCustomerEntriesAsync(scenario.CustomerIds[1]));
                Assert.Equal(QueueEntryStatus.Expired, waiting.Status);
                Assert.Equal(closing, waiting.ExpiredAtUtc);
                Assert.False(waiting.CanCancel);
            }
            await using var staffAfter = CreateContext(connectionString, scenario.TenantId);
            var completed = await new QueueManager(staffAfter, new FixedTimeProvider(closing))
                .CompleteServiceAsync(scenario.OwnerId, servingId, true);
            Assert.Equal(QueueEntryStatus.Completed, completed.Status);
        });
    }

    [SqlServerFact]
    public async Task Overnight_business_hours_use_previous_day_hours_and_current_employee_schedule()
    {
        await WithScenarioAsync(async (connectionString, scenario) =>
        {
            await using (var configuration = CreateContext(connectionString, scenario.TenantId))
            {
                var previous = await configuration.BusinessOpeningHours.SingleAsync(item =>
                    item.BusinessId == scenario.BusinessId && item.DayOfWeek == DayOfWeek.Tuesday);
                previous.ConfigureOpen(new TimeOnly(22, 0), new TimeOnly(2, 0), Now.UtcDateTime);
                var today = await configuration.BusinessOpeningHours.SingleAsync(item =>
                    item.BusinessId == scenario.BusinessId && item.DayOfWeek == DayOfWeek.Wednesday);
                today.ConfigureClosed(Now.UtcDateTime);
                var schedule = await configuration.EmployeeSchedules.SingleAsync(item =>
                    item.EmployeeId == scenario.EmployeeId);
                schedule.Update(schedule.WorkDate, new TimeOnly(0, 0), new TimeOnly(3, 0), null, Now.UtcDateTime);
                await configuration.SaveChangesAsync();
            }
            var overnight = new DateTimeOffset(2030, 1, 1, 22, 0, 0, TimeSpan.Zero);
            await using var customer = CreateContext(connectionString, null);
            var manager = new QueueManager(customer, new FixedTimeProvider(overnight));
            var availability = await manager.GetAvailabilityAsync(scenario.BusinessId, scenario.ServiceId);
            Assert.True(availability.CanJoin);
            Assert.Equal(new DateOnly(2030, 1, 2), availability.LocalDate);
            Assert.Equal(overnight.AddHours(1), availability.WindowEndsAtUtc);
            var entry = await manager.JoinAsync(scenario.CustomerIds[0], JoinRequest(scenario));
            Assert.Equal(availability.WindowEndsAtUtc, entry.WindowEndsAtUtc);
        });
    }

    [SqlServerFact]
    public async Task Closing_business_early_expires_waiting_entries_and_removes_customer_actions()
    {
        await WithScenarioAsync(async (connectionString, scenario) =>
        {
            await JoinCustomerAsync(connectionString, scenario, scenario.CustomerIds[0]);
            await using (var configuration = CreateContext(connectionString, scenario.TenantId))
            {
                var hours = await configuration.BusinessOpeningHours.SingleAsync(item =>
                    item.BusinessId == scenario.BusinessId && item.DayOfWeek == DayOfWeek.Wednesday);
                hours.ConfigureClosed(Now.AddMinutes(1).UtcDateTime);
                await configuration.SaveChangesAsync();
            }
            await using var customer = CreateContext(connectionString, null);
            var manager = new QueueManager(customer, new FixedTimeProvider(Now.AddMinutes(1)));
            var expired = Assert.Single(await manager.GetCustomerEntriesAsync(scenario.CustomerIds[0]));
            Assert.Equal(QueueEntryStatus.Expired, expired.Status);
            Assert.False(expired.CanCancel);
            Assert.Equal(Now.AddHours(7), expired.WindowEndsAtUtc);
        });
    }

    [SqlServerFact]
    public async Task Returning_at_same_clock_tick_preserves_ticket_but_moves_to_the_tail()
    {
        await WithScenarioAsync(async (connectionString, scenario) =>
        {
            await JoinCustomerAsync(connectionString, scenario, scenario.CustomerIds[0]);
            await JoinCustomerAsync(connectionString, scenario, scenario.CustomerIds[1]);
            await using var staff = CreateContext(connectionString, scenario.TenantId);
            var manager = new QueueManager(staff, new FixedTimeProvider(Now));
            var first = await manager.CallNextAsync(scenario.OwnerId, scenario.ServiceId, true);
            var returned = await manager.ReturnToQueueAsync(scenario.OwnerId, first.Id, true);
            Assert.Equal(1, returned.QueueNumber);
            Assert.True(returned.WaitingSinceUtc > Now);
            var next = await manager.CallNextAsync(scenario.OwnerId, scenario.ServiceId, true);
            Assert.Equal(2, next.QueueNumber);
            await manager.MarkNoShowAsync(scenario.OwnerId, next.Id, true);
            await using (var customer = CreateContext(connectionString, null))
            {
                var newcomer = await new QueueManager(customer, new FixedTimeProvider(Now)).JoinAsync(
                    scenario.CustomerIds[2], JoinRequest(scenario));
                Assert.Equal(1, newcomer.PeopleAhead);
                Assert.True(newcomer.WaitingSinceUtc > returned.WaitingSinceUtc);
            }
            Assert.Equal(first.Id, (await manager.CallNextAsync(scenario.OwnerId, scenario.ServiceId, true)).Id);
        });
    }

    [SqlServerFact]
    public async Task Prior_day_running_service_remains_visible_and_completable_in_default_staff_list()
    {
        await WithScenarioAsync(async (connectionString, scenario) =>
        {
            await JoinCustomerAsync(connectionString, scenario, scenario.CustomerIds[0]);
            await using (var staff = CreateContext(connectionString, scenario.TenantId))
            {
                var manager = new QueueManager(staff, new FixedTimeProvider(Now));
                var called = await manager.CallNextAsync(scenario.OwnerId, scenario.ServiceId, true);
                await manager.StartServiceAsync(scenario.OwnerId, called.Id, true);
            }
            await using var followingDay = CreateContext(connectionString, scenario.TenantId);
            var managerAfterMidnight = new QueueManager(followingDay, new FixedTimeProvider(Now.AddDays(1)));
            var running = Assert.Single(await managerAfterMidnight.GetStaffEntriesAsync(scenario.OwnerId, null, true));
            Assert.Equal(new DateOnly(2030, 1, 2), running.QueueDate);
            Assert.True(running.CanComplete);
            Assert.Empty(await managerAfterMidnight.GetStaffEntriesAsync(
                scenario.OwnerId, new DateOnly(2030, 1, 3), true));
            Assert.Equal(QueueEntryStatus.Completed, (await managerAfterMidnight.CompleteServiceAsync(
                scenario.OwnerId, running.Id, true)).Status);
        });
    }

    [SqlServerFact]
    public async Task Concurrent_booking_and_queue_join_for_same_customer_complete_without_lock_inversion()
    {
        await WithScenarioAsync(async (connectionString, scenario) =>
        {
            await using var booking = CreateContext(connectionString, null);
            await using var queue = CreateContext(connectionString, null);
            var appointment = new AppointmentManager(booking, new FixedTimeProvider(Now), new AppointmentLifecycleOptions())
                .CreateAppointmentAsync(scenario.CustomerIds[0], new CreateAppointmentDto
                {
                    BusinessId = scenario.BusinessId,
                    EmployeeId = scenario.EmployeeId,
                    EmployeeServiceId = scenario.ServiceId,
                    BookingRequestId = Guid.CreateVersion7(),
                    StartAt = Now.AddHours(1)
                });
            var entry = new QueueManager(queue, new FixedTimeProvider(Now))
                .JoinAsync(scenario.CustomerIds[0], JoinRequest(scenario));
            await Task.WhenAll(appointment, entry);
            Assert.NotEqual(Guid.Empty, await appointment);
            Assert.Equal(QueueEntryStatus.Waiting, (await entry).Status);
        });
    }

    private static JoinQueueDto JoinRequest(QueueScenario scenario, Guid? serviceId = null) => new()
    {
        BusinessId = scenario.BusinessId,
        EmployeeServiceId = serviceId ?? scenario.ServiceId
    };

    private static async Task JoinCustomerAsync(string connectionString, QueueScenario scenario, Guid customerId)
    {
        await using var customer = CreateContext(connectionString, null);
        await new QueueManager(customer, new FixedTimeProvider(Now)).JoinAsync(customerId, JoinRequest(scenario));
    }

    private static async Task WithScenarioAsync(Func<string, QueueScenario, Task> assertion)
    {
        var connectionString = CreateIsolatedDatabaseConnectionString(
            Environment.GetEnvironmentVariable(ConnectionStringVariable)
                ?? throw new InvalidOperationException("SQL Server test connection was removed."));
        try
        {
            await assertion(connectionString, await InitializeScenarioAsync(connectionString));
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
        var otherEmployeeUser = CreateUser("queue-other-employee@ayarla.test");
        var customers = Enumerable.Range(1, 3)
            .Select(index => CreateUser($"queue-customer-{index}@ayarla.test"))
            .ToArray();
        var employee = Employee.Create(tenant.Id, employeeUser.Id, "Barber");
        var otherEmployee = Employee.Create(
            tenant.Id,
            otherEmployeeUser.Id,
            "Nail technician");
        var service = EmployeeServiceEntity.CreateApproved(
            tenant.Id,
            employee.Id,
            "Walk-in haircut",
            30,
            0,
            400m);
        var policy = EmployeeQueuePolicy.CreateDaily(tenant.Id, employee.Id, service.Id, 2);
        var otherService = EmployeeServiceEntity.CreateApproved(
            tenant.Id,
            otherEmployee.Id,
            "Manicure",
            45,
            0,
            500m);
        var otherPolicy = EmployeeQueuePolicy.CreateDaily(
            tenant.Id,
            otherEmployee.Id,
            otherService.Id,
            4);
        var secondService = EmployeeServiceEntity.CreateApproved(
            tenant.Id, employee.Id, "Beard trim", 15, 0, 200m);
        var secondPolicy = EmployeeQueuePolicy.CreateDaily(
            tenant.Id, employee.Id, secondService.Id, 4);
        var business = new Business
        {
            TenantId = tenant.Id,
            OwnerId = owner.Id,
            VerificationStatus = Ayarla.Domain.Enums.BusinessVerificationStatus.Verified,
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

        context.AddRange(
            tenant,
            owner,
            employeeUser,
            otherEmployeeUser,
            employee,
            otherEmployee,
            service,
            otherService,
            policy,
            otherPolicy,
            secondService,
            secondPolicy,
            business);
        context.AddRange(customers);
        context.AddRange(Enum.GetValues<DayOfWeek>().Select(day =>
            BusinessOpeningHour.CreateOpen(business.Id, day, new TimeOnly(9, 0), new TimeOnly(18, 0))));
        context.AddRange(
            EmployeeSchedule.Create(tenant.Id, employee.Id, new DateOnly(2030, 1, 2), new TimeOnly(9, 0), new TimeOnly(18, 0)),
            EmployeeSchedule.Create(tenant.Id, otherEmployee.Id, new DateOnly(2030, 1, 2), new TimeOnly(9, 0), new TimeOnly(18, 0)));
        await context.SaveChangesAsync();
        return new QueueScenario(
            tenant.Id,
            business.Id,
            owner.Id,
            employeeUser.Id,
            employee.Id,
            otherEmployeeUser.Id,
            service.Id,
            otherService.Id,
            secondService.Id,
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
        Guid OwnerId,
        Guid EmployeeUserId,
        Guid EmployeeId,
        Guid OtherEmployeeUserId,
        Guid ServiceId,
        Guid OtherServiceId,
        Guid SecondServiceId,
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

using Ayarla.Application.Interfaces;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Ayarla.Infrastructure.Tests.Migrations;

public sealed class SqlServerAppointmentLifecycleMigrationTests
{
    private const string ConnectionStringVariable = "AYARLA_TEST_SQLSERVER";
    private const string PreviousMigration =
        "20260905224824_AddRefreshAttemptIdempotency";
    private const string CurrentMigration =
        "20260908104818_CompleteAppointmentLifecycleIntegrity";
    private static readonly DateTime LegacyCreatedAtUtc =
        new(2026, 9, 1, 8, 0, 0, DateTimeKind.Utc);

    [SqlServerFact]
    public async Task Legacy_database_is_backfilled_before_lifecycle_constraints_are_enabled()
    {
        var connectionString = CreateIsolatedDatabaseConnectionString(
            GetServerConnectionString());

        try
        {
            await using var context = CreateContext(connectionString);
            var migrator = context.GetService<IMigrator>();
            await migrator.MigrateAsync(PreviousMigration);
            var seed = await SeedLegacyLifecycleDataAsync(context);

            await migrator.MigrateAsync();

            var appointments = await context.Appointments
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(appointment => seed.AppointmentIds.Contains(appointment.Id))
                .ToListAsync();
            Assert.Equal(seed.AppointmentIds.Count, appointments.Count);
            Assert.All(appointments, appointment =>
            {
                var expected = seed.Appointments.Single(item => item.Id == appointment.Id);
                Assert.Equal(AppointmentStatusReason.LegacyImport, appointment.StatusReason);
                Assert.Null(appointment.StatusReasonNote);
                Assert.Null(appointment.BookingRequestId);
                Assert.Equal(expected.ExpectedApprovalDeadlineAtUtc, appointment.ApprovalDeadlineAtUtc);
                Assert.Equal(expected.ExpectedStatusChangedAtUtc, appointment.StatusChangedAtUtc);
            });

            var histories = await context.AppointmentStatusHistories
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(history => seed.AppointmentIds.Contains(history.AppointmentId))
                .ToListAsync();
            Assert.Equal(seed.AppointmentIds.Count, histories.Count);
            Assert.All(histories, history =>
            {
                var appointment = appointments.Single(item => item.Id == history.AppointmentId);
                Assert.Equal(appointment.TenantId, history.TenantId);
                Assert.Null(history.FromStatus);
                Assert.Equal(appointment.Status, history.ToStatus);
                Assert.Equal(AppointmentActorType.System, history.ActorType);
                Assert.Null(history.ActorUserId);
                Assert.Equal(AppointmentStatusReason.LegacyImport, history.Reason);
                Assert.Null(history.ReasonNote);
                Assert.Equal(appointment.StatusChangedAtUtc, history.ChangedAtUtc);
            });

            var reminders = await context.AppointmentReminders
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(reminder => seed.ReminderIds.Contains(reminder.Id))
                .ToListAsync();
            Assert.Equal(seed.Reminders.Count, reminders.Count);
            foreach (var reminder in reminders)
            {
                var expected = seed.Reminders.Single(item => item.Id == reminder.Id);
                if (expected.Status == ReminderDeliveryStatus.Delivered)
                {
                    Assert.Equal(ReminderDeliveryStatus.Delivered, reminder.Status);
                    Assert.Equal(expected.BackgroundJobId, reminder.BackgroundJobId);
                    Assert.Equal(expected.DeliveredAtUtc, reminder.DeliveredAtUtc);
                    continue;
                }

                Assert.Equal(ReminderDeliveryStatus.Suppressed, reminder.Status);
                Assert.Null(reminder.BackgroundJobId);
                Assert.Null(reminder.LastError);
                Assert.Null(reminder.DeliveredAtUtc);
            }

            var customer = await context.Users
                .IgnoreQueryFilters()
                .AsNoTracking()
                .SingleAsync(user => user.Id == seed.CustomerId);
            Assert.Equal(0, customer.AppointmentBookingRevision);
            Assert.Empty(await context.SecurityAuditEvents
                .IgnoreQueryFilters()
                .AsNoTracking()
                .ToListAsync());

            Assert.Equal(1, await ExecuteScalarIntAsync(
                connectionString,
                $"SELECT COUNT(*) FROM [dbo].[__EFMigrationsHistory] WHERE [MigrationId] = N'{CurrentMigration}';"));
            Assert.Equal(3, await ExecuteScalarIntAsync(
                connectionString,
                """
                SELECT COUNT(*)
                FROM sys.columns
                WHERE [object_id] = OBJECT_ID(N'[ops].[Appointments]')
                    AND [name] IN
                    (
                        N'ApprovalDeadlineAtUtc',
                        N'StatusChangedAtUtc',
                        N'StatusReason'
                    )
                    AND [is_nullable] = 0;
                """));
            Assert.Equal(1, await ExecuteScalarIntAsync(
                connectionString,
                """
                SELECT COUNT(*)
                FROM sys.columns
                WHERE [object_id] = OBJECT_ID(N'[ops].[Appointments]')
                    AND [name] = N'BookingRequestId'
                    AND [is_nullable] = 1;
                """));
            Assert.Equal(14, await ExecuteScalarIntAsync(
                connectionString,
                """
                SELECT COUNT(*)
                FROM sys.check_constraints
                WHERE [name] IN
                (
                    N'CK_Appointments_ApprovalDeadline',
                    N'CK_Appointments_Status',
                    N'CK_Appointments_StatusChangedAt',
                    N'CK_Appointments_StatusReason',
                    N'CK_Appointments_StatusReasonNote',
                    N'CK_EmployeeSchedules_TimeRange',
                    N'CK_AppointmentStatusHistories_Actor',
                    N'CK_AppointmentStatusHistories_Reason',
                    N'CK_AppointmentStatusHistories_ReasonNote',
                    N'CK_AppointmentStatusHistories_Status',
                    N'CK_SecurityAuditEvents_EventType',
                    N'CK_SecurityAuditEvents_ReasonCode',
                    N'CK_SecurityAuditEvents_Summary',
                    N'CK_SecurityAuditEvents_TargetEntityType'
                )
                    AND [is_disabled] = 0
                    AND [is_not_trusted] = 0;
                """));
            Assert.Equal(5, await ExecuteScalarIntAsync(
                connectionString,
                """
                SELECT COUNT(*)
                FROM sys.foreign_keys
                WHERE [name] IN
                (
                    N'FK_AppointmentStatusHistories_Appointments_TenantId_AppointmentId',
                    N'FK_AppointmentStatusHistories_Tenants_TenantId',
                    N'FK_AppointmentStatusHistories_Users_ActorUserId',
                    N'FK_SecurityAuditEvents_Tenants_TenantId',
                    N'FK_SecurityAuditEvents_Users_ActorUserId'
                )
                    AND [is_disabled] = 0
                    AND [is_not_trusted] = 0;
                """));

            var bookingFilter = await GetIndexFilterAsync(
                connectionString,
                "ops",
                "Appointments",
                "IX_Appointments_CustomerId_BookingRequestId",
                expectedUnique: true);
            Assert.Equal(
                "[BookingRequestId]ISNOTNULL",
                NormalizeSqlPredicate(bookingFilter));
            var scheduleFilter = await GetIndexFilterAsync(
                connectionString,
                "ops",
                "EmployeeSchedules",
                "IX_EmployeeSchedules_TenantId_EmployeeId_WorkDate_StartsAt",
                expectedUnique: true);
            Assert.Equal("[IsActive]=1", NormalizeSqlPredicate(scheduleFilter));
            var approvalFilter = await GetIndexFilterAsync(
                connectionString,
                "ops",
                "Appointments",
                "IX_Appointments_Status_ApprovalDeadlineAtUtc",
                expectedUnique: false);
            var normalizedApprovalFilter = NormalizeSqlPredicate(approvalFilter);
            Assert.Contains("[IsActive]=1", normalizedApprovalFilter);
            Assert.Contains("[Status]=1", normalizedApprovalFilter);

            Assert.Equal(0, await ExecuteScalarIntAsync(
                connectionString,
                """
                SELECT COUNT(*)
                FROM [ops].[Appointments]
                WHERE [ApprovalDeadlineAtUtc] < [CreatedAt]
                    OR [ApprovalDeadlineAtUtc] > [StartAtUtc]
                    OR [StatusChangedAtUtc] < [CreatedAt];
                """));
            Assert.Equal(0, await ExecuteScalarIntAsync(
                connectionString,
                """
                SELECT COUNT(*)
                FROM [ops].[AppointmentReminders] AS reminder
                INNER JOIN [ops].[Appointments] AS appointment
                    ON appointment.[TenantId] = reminder.[TenantId]
                    AND appointment.[Id] = reminder.[AppointmentId]
                WHERE appointment.[Status] = 1
                    AND reminder.[Status] <> 3
                    AND
                    (
                        reminder.[Status] <> 5
                        OR reminder.[BackgroundJobId] IS NOT NULL
                        OR reminder.[LastError] IS NOT NULL
                    );
                """));
            Assert.Equal(0, await ExecuteScalarIntAsync(
                connectionString,
                """
                SELECT COUNT(*)
                FROM
                (
                    SELECT [CustomerId], [BookingRequestId]
                    FROM [ops].[Appointments]
                    WHERE [BookingRequestId] IS NOT NULL
                    GROUP BY [CustomerId], [BookingRequestId]
                    HAVING COUNT_BIG(*) > 1
                ) AS duplicate_booking_requests;
                """));
            await AssertNoConstraintViolationsAsync(connectionString);
        }
        finally
        {
            await DeleteDatabaseAsync(connectionString);
        }
    }

    [SqlServerFact]
    public async Task Invalid_legacy_schedule_aborts_before_schema_changes_are_applied()
    {
        var connectionString = CreateIsolatedDatabaseConnectionString(
            GetServerConnectionString());

        try
        {
            await using var context = CreateContext(connectionString);
            var migrator = context.GetService<IMigrator>();
            await migrator.MigrateAsync(PreviousMigration);
            var principals = await SeedLegacyPrincipalsAsync(context);
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO [ops].[EmployeeSchedules]
                (
                    [Id], [TenantId], [EmployeeId], [WorkDate], [StartsAt], [EndsAt],
                    [Notes], [CreatedAt], [UpdatedAt], [IsActive]
                )
                VALUES
                (
                    {Guid.CreateVersion7()}, {principals.TenantId}, {principals.EmployeeId},
                    {new DateOnly(2026, 9, 2)}, {new TimeOnly(10, 0)}, {new TimeOnly(9, 0)},
                    NULL, {LegacyCreatedAtUtc}, NULL, CAST(1 AS bit)
                );
                """);

            var exception = await Assert.ThrowsAsync<SqlException>(() => migrator.MigrateAsync());
            Assert.Equal(51004, exception.Number);
            Assert.Equal(0, await ExecuteScalarIntAsync(
                connectionString,
                $"SELECT COUNT(*) FROM [dbo].[__EFMigrationsHistory] WHERE [MigrationId] = N'{CurrentMigration}';"));
            Assert.Equal(0, await ExecuteScalarIntAsync(
                connectionString,
                """
                SELECT COUNT(*)
                FROM sys.columns
                WHERE [object_id] = OBJECT_ID(N'[ops].[Appointments]')
                    AND [name] = N'ApprovalDeadlineAtUtc';
                """));
            Assert.Equal(0, await ExecuteScalarIntAsync(
                connectionString,
                """
                SELECT COUNT(*)
                FROM sys.check_constraints
                WHERE [parent_object_id] = OBJECT_ID(N'[ops].[EmployeeSchedules]')
                    AND [name] = N'CK_EmployeeSchedules_TimeRange';
                """));
            Assert.Null(await ExecuteScalarStringAsync(
                connectionString,
                """
                SELECT [filter_definition]
                FROM sys.indexes
                WHERE [object_id] = OBJECT_ID(N'[ops].[EmployeeSchedules]')
                    AND [name] = N'IX_EmployeeSchedules_TenantId_EmployeeId_WorkDate_StartsAt';
                """));
        }
        finally
        {
            await DeleteDatabaseAsync(connectionString);
        }
    }

    private static async Task<LegacyLifecycleSeed> SeedLegacyLifecycleDataAsync(
        AppDbContext context)
    {
        var principals = await SeedLegacyPrincipalsAsync(context);
        var appointments = new List<LegacyAppointmentSeed>
        {
            CreateAppointmentSeed(AppointmentStatus.Pending, 1, updatedAtUtc: null),
            CreateAppointmentSeed(
                AppointmentStatus.Approved,
                20,
                LegacyCreatedAtUtc.AddHours(2)),
            CreateAppointmentSeed(
                AppointmentStatus.Completed,
                22,
                LegacyCreatedAtUtc.AddHours(3)),
            CreateAppointmentSeed(
                AppointmentStatus.Canceled,
                24,
                LegacyCreatedAtUtc.AddMinutes(-1)),
            CreateAppointmentSeed(AppointmentStatus.NoShow, 26, updatedAtUtc: null),
            CreateAppointmentSeed(AppointmentStatus.Pending, 28, updatedAtUtc: null),
            CreateAppointmentSeed(AppointmentStatus.Pending, 30, updatedAtUtc: null),
            CreateAppointmentSeed(AppointmentStatus.Pending, 32, updatedAtUtc: null),
            CreateAppointmentSeed(AppointmentStatus.Pending, 34, updatedAtUtc: null)
        };

        foreach (var appointment in appointments)
        {
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO [ops].[Appointments]
                (
                    [Id], [TenantId], [CustomerId], [EmployeeId], [EmployeeServiceId],
                    [StartAtUtc], [EndAtUtc], [ReservedUntilUtc], [Status], [TotalPrice],
                    [CustomerNote], [CreatedAt], [UpdatedAt], [IsActive]
                )
                VALUES
                (
                    {appointment.Id}, {principals.TenantId}, {principals.CustomerId},
                    {principals.EmployeeId}, {principals.EmployeeServiceId},
                    {appointment.StartAtUtc}, {appointment.StartAtUtc.AddMinutes(30)},
                    {appointment.StartAtUtc.AddMinutes(40)}, {(int)appointment.Status}, 100.00,
                    NULL, {appointment.CreatedAtUtc}, {appointment.UpdatedAtUtc}, CAST(1 AS bit)
                );
                """);
        }

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO [ops].[EmployeeSchedules]
            (
                [Id], [TenantId], [EmployeeId], [WorkDate], [StartsAt], [EndsAt],
                [Notes], [CreatedAt], [UpdatedAt], [IsActive]
            )
            VALUES
            (
                {Guid.CreateVersion7()}, {principals.TenantId}, {principals.EmployeeId},
                {new DateOnly(2026, 9, 2)}, {new TimeOnly(9, 0)}, {new TimeOnly(17, 0)},
                NULL, {LegacyCreatedAtUtc}, NULL, CAST(1 AS bit)
            );
            """);

        var pendingAppointments = appointments
            .Where(appointment => appointment.Status == AppointmentStatus.Pending)
            .ToArray();
        var reminders = new[]
        {
            CreateReminderSeed(pendingAppointments[0], ReminderDeliveryStatus.Pending, 0),
            CreateReminderSeed(pendingAppointments[1], ReminderDeliveryStatus.Processing, 1),
            CreateReminderSeed(pendingAppointments[2], ReminderDeliveryStatus.Delivered, 1),
            CreateReminderSeed(pendingAppointments[3], ReminderDeliveryStatus.Failed, 1),
            CreateReminderSeed(pendingAppointments[4], ReminderDeliveryStatus.Suppressed, 1)
        };
        foreach (var reminder in reminders)
        {
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO [ops].[AppointmentReminders]
                (
                    [Id], [TenantId], [AppointmentId], [RecipientUserId], [Type], [DueAtUtc],
                    [BackgroundJobId], [Status], [AttemptCount], [LastAttemptAtUtc],
                    [DeliveredAtUtc], [LastError], [CreatedAt], [UpdatedAt], [IsActive]
                )
                VALUES
                (
                    {reminder.Id}, {principals.TenantId}, {reminder.AppointmentId},
                    {principals.CustomerId}, 1, {LegacyCreatedAtUtc},
                    {reminder.BackgroundJobId}, {(int)reminder.Status}, {reminder.AttemptCount},
                    {reminder.LastAttemptAtUtc}, {reminder.DeliveredAtUtc}, {reminder.LastError},
                    {LegacyCreatedAtUtc}, NULL, CAST(1 AS bit)
                );
                """);
        }

        return new LegacyLifecycleSeed(
            principals.CustomerId,
            appointments,
            reminders);
    }

    private static async Task<LegacyPrincipals> SeedLegacyPrincipalsAsync(AppDbContext context)
    {
        var tenantId = Guid.CreateVersion7();
        var customerId = Guid.CreateVersion7();
        var employeeUserId = Guid.CreateVersion7();
        var employeeId = Guid.CreateVersion7();
        var employeeServiceId = Guid.CreateVersion7();

        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO [dbo].[Tenants]
                ([Id], [Name], [Slug], [CreatedAt], [UpdatedAt], [IsActive])
            VALUES
                ({tenantId}, N'Legacy migration tenant', {"legacy-" + tenantId.ToString("N")},
                 {LegacyCreatedAtUtc}, NULL, CAST(1 AS bit));

            INSERT INTO [dbo].[Users]
                ([Id], [FirstName], [LastName], [Email], [PasswordHash],
                 [NormalizedEmail], [CreatedAt], [UpdatedAt], [IsActive])
            VALUES
                ({customerId}, N'Legacy', N'Customer',
                 {"customer-" + customerId.ToString("N") + "@ayarla.test"}, N'test',
                 {"CUSTOMER-" + customerId.ToString("N") + "@AYARLA.TEST"},
                 {LegacyCreatedAtUtc}, NULL, CAST(1 AS bit)),
                ({employeeUserId}, N'Legacy', N'Employee',
                 {"employee-" + employeeUserId.ToString("N") + "@ayarla.test"}, N'test',
                 {"EMPLOYEE-" + employeeUserId.ToString("N") + "@AYARLA.TEST"},
                 {LegacyCreatedAtUtc}, NULL, CAST(1 AS bit));

            INSERT INTO [ops].[Employees]
                ([Id], [TenantId], [Title], [CreatedAt], [UpdatedAt], [IsActive], [UserId])
            VALUES
                ({employeeId}, {tenantId}, N'Legacy employee', {LegacyCreatedAtUtc},
                 NULL, CAST(1 AS bit), {employeeUserId});

            INSERT INTO [ops].[EmployeeServices]
            (
                [Id], [TenantId], [EmployeeId], [ServiceName], [DurationInMinutes], [Price],
                [CreatedAt], [UpdatedAt], [IsActive], [ApprovalStatus], [BufferInMinutes],
                [ProposedBufferInMinutes], [ProposedDurationInMinutes], [RejectionReason]
            )
            VALUES
            (
                {employeeServiceId}, {tenantId}, {employeeId}, N'Legacy service', 30, 100.00,
                {LegacyCreatedAtUtc}, NULL, CAST(1 AS bit), 2, 10, 10, 30, NULL
            );
            """);

        return new LegacyPrincipals(tenantId, customerId, employeeId, employeeServiceId);
    }

    private static LegacyAppointmentSeed CreateAppointmentSeed(
        AppointmentStatus status,
        int startAfterHours,
        DateTime? updatedAtUtc)
    {
        var startAtUtc = LegacyCreatedAtUtc.AddHours(startAfterHours);
        var slaDeadline = LegacyCreatedAtUtc.AddHours(12);
        return new LegacyAppointmentSeed(
            Guid.CreateVersion7(),
            status,
            LegacyCreatedAtUtc,
            updatedAtUtc,
            startAtUtc,
            startAtUtc <= slaDeadline ? startAtUtc : slaDeadline,
            updatedAtUtc is null || updatedAtUtc < LegacyCreatedAtUtc
                ? LegacyCreatedAtUtc
                : updatedAtUtc.Value);
    }

    private static LegacyReminderSeed CreateReminderSeed(
        LegacyAppointmentSeed appointment,
        ReminderDeliveryStatus status,
        int attemptCount)
    {
        var attemptedAtUtc = attemptCount == 0 ? (DateTime?)null : LegacyCreatedAtUtc.AddMinutes(5);
        var deliveredAtUtc = status == ReminderDeliveryStatus.Delivered
            ? LegacyCreatedAtUtc.AddMinutes(6)
            : (DateTime?)null;
        var lastError = status is ReminderDeliveryStatus.Failed or ReminderDeliveryStatus.Suppressed
            ? "legacy-error"
            : null;
        return new LegacyReminderSeed(
            Guid.CreateVersion7(),
            appointment.Id,
            status,
            attemptCount,
            attemptedAtUtc,
            deliveredAtUtc,
            lastError,
            $"legacy-job-{(int)status}");
    }

    private static async Task<string> GetIndexFilterAsync(
        string connectionString,
        string schema,
        string table,
        string index,
        bool expectedUnique)
    {
        var result = await ExecuteScalarStringAsync(
            connectionString,
            $"""
            SELECT [filter_definition]
            FROM sys.indexes
            WHERE [object_id] = OBJECT_ID(N'[{schema}].[{table}]')
                AND [name] = N'{index}'
                AND [is_unique] = {(expectedUnique ? 1 : 0)};
            """);
        return Assert.IsType<string>(result);
    }

    private static string NormalizeSqlPredicate(string value) => value
        .Replace(" ", string.Empty, StringComparison.Ordinal)
        .Replace("(", string.Empty, StringComparison.Ordinal)
        .Replace(")", string.Empty, StringComparison.Ordinal);

    private static async Task<int> ExecuteScalarIntAsync(
        string connectionString,
        string commandText)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(commandText, connection);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static async Task<string?> ExecuteScalarStringAsync(
        string connectionString,
        string commandText)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(commandText, connection);
        var result = await command.ExecuteScalarAsync();
        return result is null or DBNull ? null : Convert.ToString(result);
    }

    private static async Task AssertNoConstraintViolationsAsync(string connectionString)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "DBCC CHECKCONSTRAINTS WITH ALL_CONSTRAINTS;",
            connection);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.False(await reader.ReadAsync());
    }

    private static string GetServerConnectionString() =>
        Environment.GetEnvironmentVariable(ConnectionStringVariable)
        ?? throw new InvalidOperationException(
            $"{ConnectionStringVariable} was removed after test discovery.");

    private static string CreateIsolatedDatabaseConnectionString(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString)
        {
            InitialCatalog = $"Ayarla_LifecycleMigration_{Guid.NewGuid():N}"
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

    private static async Task DeleteDatabaseAsync(string connectionString)
    {
        await using var cleanup = CreateContext(connectionString);
        await cleanup.Database.EnsureDeletedAsync();
    }

    private sealed record LegacyPrincipals(
        Guid TenantId,
        Guid CustomerId,
        Guid EmployeeId,
        Guid EmployeeServiceId);

    private sealed record LegacyAppointmentSeed(
        Guid Id,
        AppointmentStatus Status,
        DateTime CreatedAtUtc,
        DateTime? UpdatedAtUtc,
        DateTime StartAtUtc,
        DateTime ExpectedApprovalDeadlineAtUtc,
        DateTime ExpectedStatusChangedAtUtc);

    private sealed record LegacyReminderSeed(
        Guid Id,
        Guid AppointmentId,
        ReminderDeliveryStatus Status,
        int AttemptCount,
        DateTime? LastAttemptAtUtc,
        DateTime? DeliveredAtUtc,
        string? LastError,
        string BackgroundJobId);

    private sealed record LegacyLifecycleSeed(
        Guid CustomerId,
        IReadOnlyList<LegacyAppointmentSeed> Appointments,
        IReadOnlyList<LegacyReminderSeed> Reminders)
    {
        public IReadOnlyList<Guid> AppointmentIds =>
            Appointments.Select(appointment => appointment.Id).ToArray();

        public IReadOnlyList<Guid> ReminderIds =>
            Reminders.Select(reminder => reminder.Id).ToArray();
    }

    private sealed class TestTenantService : ITenantService
    {
        public Guid? GetTenantId() => null;
    }
}

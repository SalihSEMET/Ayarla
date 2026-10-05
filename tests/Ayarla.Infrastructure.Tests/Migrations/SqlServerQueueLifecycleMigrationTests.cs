using Ayarla.Application.Interfaces;
using Ayarla.Domain.Enums;
using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Ayarla.Infrastructure.Tests.Migrations;

public sealed class SqlServerQueueLifecycleMigrationTests
{
    private const string PreviousMigration =
        "20260908104818_CompleteAppointmentLifecycleIntegrity";
    private const string CurrentMigrationSuffix = "_CompleteQueueLifecycleIntegrity";
    private static readonly DateTime LegacyJoinedAtUtc =
        new(2026, 9, 1, 8, 0, 0, DateTimeKind.Utc);

    [SqlServerFact]
    public async Task Legacy_queue_timestamps_are_backfilled_without_inventing_a_window()
    {
        var connectionString = CreateIsolatedDatabaseConnectionString();
        try
        {
            await using var context = CreateContext(connectionString);
            var migrator = context.GetService<IMigrator>();
            await migrator.MigrateAsync(PreviousMigration);
            var seed = await SeedLegacyDataAsync(context);

            await migrator.MigrateAsync(GetCurrentMigration(context));

            var ids = seed.Select(entry => entry.Id).ToArray();
            var entries = await context.QueueEntries
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(entry => ids.Contains(entry.Id))
                .ToListAsync();
            Assert.Equal(seed.Count, entries.Count);
            foreach (var entry in entries)
            {
                var expected = seed.Single(item => item.Id == entry.Id);
                Assert.Equal(expected.Status, entry.Status);
                Assert.Equal(expected.JoinedAtUtc, entry.JoinedAtUtc);
                Assert.Equal(expected.JoinedAtUtc, entry.WaitingSinceUtc);
                Assert.Equal(DateTimeKind.Utc, entry.WaitingSinceUtc.Kind);
                Assert.Null(entry.WindowEndsAtUtc);
                Assert.Equal(expected.CalledAtUtc, entry.CalledAtUtc);
                Assert.Equal(expected.CalledAtUtc?.AddMinutes(5), entry.CalledExpiresAtUtc);
                Assert.Equal(
                    expected.Status == QueueEntryStatus.Expired
                        ? expected.UpdatedAtUtc is { } updatedAtUtc && updatedAtUtc > expected.JoinedAtUtc
                            ? updatedAtUtc
                            : expected.JoinedAtUtc
                        : (DateTime?)null,
                    entry.ExpiredAtUtc);
                Assert.Null(entry.NoShowAtUtc);
                Assert.Equal(expected.ServiceStartedAtUtc, entry.ServiceStartedAtUtc);
                Assert.Equal(expected.CompletedAtUtc, entry.CompletedAtUtc);
                Assert.Equal(expected.CancelledAtUtc, entry.CancelledAtUtc);
            }

            Assert.Equal(1, await CountMigrationAsync(connectionString, GetCurrentMigration(context)));
            Assert.Equal(1, await CountQueueColumnsAsync(connectionString, nullable: false));
            Assert.Equal(4, await CountQueueColumnsAsync(connectionString, nullable: true));
            Assert.Equal(3, await ExecuteScalarIntAsync(connectionString,
                """
                SELECT COUNT(*) FROM sys.check_constraints
                WHERE [parent_object_id] = OBJECT_ID(N'[ops].[QueueEntries]')
                    AND [name] IN
                    (
                        N'CK_QueueEntries_Window',
                        N'CK_QueueEntries_CallDeadline',
                        N'CK_QueueEntries_TerminalTime'
                    )
                    AND [is_disabled] = 0 AND [is_not_trusted] = 0;
                """));
            var filter = await ExecuteScalarStringAsync(connectionString,
                """
                SELECT [filter_definition] FROM sys.indexes
                WHERE [object_id] = OBJECT_ID(N'[ops].[QueueEntries]')
                    AND [name] = N'IX_QueueEntries_TenantId_EmployeeId'
                    AND [is_unique] = 1;
                """);
            var normalizedFilter = NormalizePredicate(Assert.IsType<string>(filter));
            Assert.Contains("[IsActive]=1", normalizedFilter);
            Assert.True(normalizedFilter.Contains("[Status]IN2,3", StringComparison.Ordinal)
                || normalizedFilter.Contains("[Status]=2OR[Status]=3", StringComparison.Ordinal));
            Assert.Equal(1, await ExecuteScalarIntAsync(connectionString,
                """
                SELECT COUNT(*) FROM sys.indexes
                WHERE [object_id] = OBJECT_ID(N'[ops].[QueueEntries]')
                    AND [name] = N'IX_QueueEntries_Status_WindowEndsAtUtc_CalledExpiresAtUtc';
                """));
            await AssertNoConstraintViolationsAsync(connectionString);
        }
        finally
        {
            await DeleteDatabaseAsync(connectionString);
        }
    }

    [SqlServerFact]
    public async Task New_schema_rejects_invalid_timestamps_and_a_second_active_call()
    {
        var connectionString = CreateIsolatedDatabaseConnectionString();
        try
        {
            await using var context = CreateContext(connectionString);
            var migrator = context.GetService<IMigrator>();
            await migrator.MigrateAsync(PreviousMigration);
            var seed = await SeedLegacyDataAsync(context);
            await migrator.MigrateAsync(GetCurrentMigration(context));
            var waiting = seed.Single(entry => entry.Status == QueueEntryStatus.Waiting);
            var called = seed.Single(entry => entry.Status == QueueEntryStatus.Called);
            var expired = seed.First(entry => entry.Status == QueueEntryStatus.Expired);

            await AssertCheckConstraintFailureAsync(context,
                $"""
                UPDATE [ops].[QueueEntries] SET [WaitingSinceUtc] = {waiting.JoinedAtUtc.AddTicks(-1)}
                WHERE [Id] = {waiting.Id};
                """, "CK_QueueEntries_Window");
            await AssertCheckConstraintFailureAsync(context,
                $"""
                UPDATE [ops].[QueueEntries] SET [WindowEndsAtUtc] = {waiting.JoinedAtUtc}
                WHERE [Id] = {waiting.Id};
                """, "CK_QueueEntries_Window");
            await AssertCheckConstraintFailureAsync(context,
                $"""
                UPDATE [ops].[QueueEntries] SET [CalledExpiresAtUtc] = [CalledAtUtc]
                WHERE [Id] = {called.Id};
                """, "CK_QueueEntries_CallDeadline");
            await AssertCheckConstraintFailureAsync(context,
                $"""
                UPDATE [ops].[QueueEntries] SET [CalledExpiresAtUtc] = NULL
                WHERE [Id] = {called.Id};
                """, "CK_QueueEntries_CallDeadline");
            await AssertCheckConstraintFailureAsync(context,
                $"""
                UPDATE [ops].[QueueEntries] SET [ExpiredAtUtc] = NULL
                WHERE [Id] = {expired.Id};
                """, "CK_QueueEntries_TerminalTime");
            await AssertCheckConstraintFailureAsync(context,
                $"""
                UPDATE [ops].[QueueEntries] SET [Status] = 7, [NoShowAtUtc] = NULL
                WHERE [Id] = {called.Id};
                """, "CK_QueueEntries_TerminalTime");
            await AssertCheckConstraintFailureAsync(context,
                $"""
                UPDATE [ops].[QueueEntries]
                SET [Status] = 7, [NoShowAtUtc] = {called.CalledAtUtc!.Value.AddTicks(-1)}
                WHERE [Id] = {called.Id};
                """, "CK_QueueEntries_TerminalTime");

            var uniquenessFailure = await Assert.ThrowsAsync<SqlException>(() =>
                context.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    UPDATE [ops].[QueueEntries]
                    SET [Status] = 2,
                        [CalledAtUtc] = {waiting.JoinedAtUtc.AddMinutes(1)},
                        [CalledExpiresAtUtc] = {waiting.JoinedAtUtc.AddMinutes(6)}
                    WHERE [Id] = {waiting.Id};
                    """));
            Assert.True(uniquenessFailure.Number is 2601 or 2627);
            Assert.Contains("IX_QueueEntries_TenantId_EmployeeId", uniquenessFailure.Message);

            await context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                UPDATE [ops].[QueueEntries]
                SET [Status] = 7, [NoShowAtUtc] = {called.CalledAtUtc!.Value.AddMinutes(1)},
                    [UpdatedAt] = {called.CalledAtUtc.Value.AddMinutes(1)}
                WHERE [Id] = {called.Id};
                """);
            Assert.Equal(7, await ExecuteScalarIntAsync(connectionString,
                $"SELECT [Status] FROM [ops].[QueueEntries] WHERE [Id] = '{called.Id:D}';"));
            await AssertCheckConstraintFailureAsync(context,
                $"UPDATE [ops].[QueueEntries] SET [Status] = 8 WHERE [Id] = {waiting.Id};",
                "CK_QueueEntries_");
            await AssertNoConstraintViolationsAsync(connectionString);
        }
        finally
        {
            await DeleteDatabaseAsync(connectionString);
        }
    }

    [SqlServerFact]
    public async Task Multiple_legacy_called_or_serving_entries_abort_the_upgrade_without_partial_schema()
    {
        var connectionString = CreateIsolatedDatabaseConnectionString();
        try
        {
            await using var context = CreateContext(connectionString);
            var migrator = context.GetService<IMigrator>();
            await migrator.MigrateAsync(PreviousMigration);
            var principals = await SeedLegacyPrincipalsAsync(context);
            await InsertLegacyEntryAsync(context, principals,
                CreateLegacyEntry(QueueEntryStatus.Called, dayOffset: 0));
            await InsertLegacyEntryAsync(context, principals,
                CreateLegacyEntry(QueueEntryStatus.Serving, dayOffset: 1));

            var exception = await Assert.ThrowsAsync<SqlException>(() =>
                migrator.MigrateAsync(GetCurrentMigration(context)));

            Assert.Equal(51021, exception.Number);
            Assert.Contains("queue", exception.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, await CountMigrationAsync(connectionString, GetCurrentMigration(context)));
            Assert.Equal(0, await CountQueueColumnsAsync(connectionString));
            Assert.Equal(1, await CountLegacyEmployeeIndexAsync(connectionString));
            Assert.Equal(2, await ExecuteScalarIntAsync(connectionString,
                "SELECT COUNT(*) FROM [ops].[QueueEntries] WHERE [Status] IN (2, 3);"));
        }
        finally
        {
            await DeleteDatabaseAsync(connectionString);
        }
    }

    [SqlServerFact]
    public async Task Compatible_queue_data_survives_rollback_and_reupgrade()
    {
        var connectionString = CreateIsolatedDatabaseConnectionString();
        try
        {
            await using var context = CreateContext(connectionString);
            var migrator = context.GetService<IMigrator>();
            await migrator.MigrateAsync(PreviousMigration);
            var seed = await SeedLegacyDataAsync(context);
            var currentMigration = GetCurrentMigration(context);
            await migrator.MigrateAsync(currentMigration);

            await migrator.MigrateAsync(PreviousMigration);

            Assert.Equal(0, await CountMigrationAsync(connectionString, currentMigration));
            Assert.Equal(1, await CountMigrationAsync(connectionString, PreviousMigration));
            Assert.Equal(0, await CountQueueColumnsAsync(connectionString));
            Assert.Equal(1, await CountLegacyEmployeeIndexAsync(connectionString));
            Assert.Equal(0, await ExecuteScalarIntAsync(connectionString,
                """
                SELECT COUNT(*) FROM sys.indexes
                WHERE [object_id] = OBJECT_ID(N'[ops].[QueueEntries]')
                    AND [name] = N'IX_QueueEntries_Status_WindowEndsAtUtc_CalledExpiresAtUtc';
                """));
            Assert.Equal(seed.Count, await ExecuteScalarIntAsync(connectionString,
                "SELECT COUNT(*) FROM [ops].[QueueEntries];"));
            Assert.Equal(2, await ExecuteScalarIntAsync(connectionString,
                """
                SELECT COUNT(*) FROM sys.check_constraints
                WHERE [parent_object_id] = OBJECT_ID(N'[ops].[QueueEntries]')
                    AND [name] IN (N'CK_QueueEntries_Status', N'CK_QueueEntries_Lifecycle')
                    AND [is_disabled] = 0 AND [is_not_trusted] = 0;
                """));
            await AssertNoConstraintViolationsAsync(connectionString);

            await migrator.MigrateAsync(currentMigration);

            Assert.Equal(1, await CountMigrationAsync(connectionString, currentMigration));
            Assert.Equal(5, await CountQueueColumnsAsync(connectionString));
            Assert.Equal(seed.Count, await ExecuteScalarIntAsync(connectionString,
                "SELECT COUNT(*) FROM [ops].[QueueEntries] WHERE [WaitingSinceUtc] = [JoinedAtUtc];"));
            await AssertNoConstraintViolationsAsync(connectionString);
        }
        finally
        {
            await DeleteDatabaseAsync(connectionString);
        }
    }

    [SqlServerFact]
    public async Task No_show_data_blocks_rollback_and_preserves_the_new_schema()
    {
        var connectionString = CreateIsolatedDatabaseConnectionString();
        try
        {
            await using var context = CreateContext(connectionString);
            var migrator = context.GetService<IMigrator>();
            await migrator.MigrateAsync(PreviousMigration);
            var principals = await SeedLegacyPrincipalsAsync(context);
            var called = CreateLegacyEntry(QueueEntryStatus.Called, dayOffset: 0);
            await InsertLegacyEntryAsync(context, principals, called);
            var currentMigration = GetCurrentMigration(context);
            await migrator.MigrateAsync(currentMigration);
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"""
                UPDATE [ops].[QueueEntries]
                SET [Status] = 7, [NoShowAtUtc] = {called.CalledAtUtc!.Value.AddMinutes(1)},
                    [UpdatedAt] = {called.CalledAtUtc.Value.AddMinutes(1)}
                WHERE [Id] = {called.Id};
                """);

            var exception = await Assert.ThrowsAsync<SqlException>(() =>
                migrator.MigrateAsync(PreviousMigration));

            Assert.Equal(51022, exception.Number);
            Assert.Contains("rollback", exception.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(1, await CountMigrationAsync(connectionString, currentMigration));
            Assert.Equal(5, await CountQueueColumnsAsync(connectionString));
            Assert.Equal(1, await ExecuteScalarIntAsync(connectionString,
                "SELECT COUNT(*) FROM [ops].[QueueEntries] WHERE [Status] = 7 AND [NoShowAtUtc] IS NOT NULL;"));
            await AssertNoConstraintViolationsAsync(connectionString);
        }
        finally
        {
            await DeleteDatabaseAsync(connectionString);
        }
    }

    private static async Task<IReadOnlyList<LegacyQueueEntry>> SeedLegacyDataAsync(AppDbContext context)
    {
        var principals = await SeedLegacyPrincipalsAsync(context);
        var entries = new[]
        {
            CreateLegacyEntry(QueueEntryStatus.Waiting, dayOffset: 0),
            CreateLegacyEntry(QueueEntryStatus.Called, dayOffset: 1),
            CreateLegacyEntry(QueueEntryStatus.Completed, dayOffset: 2),
            CreateLegacyEntry(QueueEntryStatus.Expired, dayOffset: 3),
            CreateLegacyEntry(QueueEntryStatus.Expired, dayOffset: 4, useUpdatedAt: false),
            CreateLegacyEntry(QueueEntryStatus.Cancelled, dayOffset: 5),
            CreateLegacyEntry(QueueEntryStatus.Expired, dayOffset: 6, updatedBeforeJoining: true)
        };
        foreach (var entry in entries)
        {
            await InsertLegacyEntryAsync(context, principals, entry);
        }

        return entries;
    }

    private static async Task<LegacyPrincipals> SeedLegacyPrincipalsAsync(AppDbContext context)
    {
        var tenantId = Guid.CreateVersion7();
        var customerId = Guid.CreateVersion7();
        var employeeUserId = Guid.CreateVersion7();
        var employeeId = Guid.CreateVersion7();
        var serviceId = Guid.CreateVersion7();
        var policyId = Guid.CreateVersion7();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO [dbo].[Tenants]
                ([Id], [Name], [Slug], [CreatedAt], [UpdatedAt], [IsActive])
            VALUES
                ({tenantId}, N'Legacy queue migration tenant', {"legacy-queue-" + tenantId.ToString("N")},
                 {LegacyJoinedAtUtc}, NULL, CAST(1 AS bit));

            INSERT INTO [dbo].[Users]
                ([Id], [FirstName], [LastName], [Email], [PasswordHash],
                 [NormalizedEmail], [CreatedAt], [UpdatedAt], [IsActive])
            VALUES
                ({customerId}, N'Legacy', N'Customer',
                 {"customer-" + customerId.ToString("N") + "@ayarla.test"}, N'test',
                 {"CUSTOMER-" + customerId.ToString("N") + "@AYARLA.TEST"},
                 {LegacyJoinedAtUtc}, NULL, CAST(1 AS bit)),
                ({employeeUserId}, N'Legacy', N'Employee',
                 {"employee-" + employeeUserId.ToString("N") + "@ayarla.test"}, N'test',
                 {"EMPLOYEE-" + employeeUserId.ToString("N") + "@AYARLA.TEST"},
                 {LegacyJoinedAtUtc}, NULL, CAST(1 AS bit));

            INSERT INTO [ops].[Employees]
                ([Id], [TenantId], [Title], [CreatedAt], [UpdatedAt], [IsActive], [UserId])
            VALUES
                ({employeeId}, {tenantId}, N'Legacy employee', {LegacyJoinedAtUtc},
                 NULL, CAST(1 AS bit), {employeeUserId});

            INSERT INTO [ops].[EmployeeServices]
            (
                [Id], [TenantId], [EmployeeId], [ServiceName], [DurationInMinutes], [Price],
                [CreatedAt], [UpdatedAt], [IsActive], [ApprovalStatus], [BufferInMinutes],
                [ProposedBufferInMinutes], [ProposedDurationInMinutes], [RejectionReason]
            )
            VALUES
            (
                {serviceId}, {tenantId}, {employeeId}, N'Legacy queue service', 30, 100.00,
                {LegacyJoinedAtUtc}, NULL, CAST(1 AS bit), 2, 10, 10, 30, NULL
            );

            INSERT INTO [ops].[EmployeeQueuePolicies]
            (
                [Id], [TenantId], [EmployeeId], [EmployeeServiceId], [CapacityMode],
                [DailyQuota], [MorningQuota], [AfternoonQuota], [AfternoonStartsAt],
                [CreatedAt], [UpdatedAt], [IsActive]
            )
            VALUES
            (
                {policyId}, {tenantId}, {employeeId}, {serviceId}, 1,
                25, NULL, NULL, NULL, {LegacyJoinedAtUtc}, NULL, CAST(1 AS bit)
            );
            """);
        return new LegacyPrincipals(tenantId, customerId, employeeId, serviceId, policyId);
    }

    private static LegacyQueueEntry CreateLegacyEntry(
        QueueEntryStatus status, int dayOffset, bool useUpdatedAt = true,
        bool updatedBeforeJoining = false)
    {
        var joinedAtUtc = LegacyJoinedAtUtc.AddDays(dayOffset);
        var calledAtUtc = status is QueueEntryStatus.Called or QueueEntryStatus.Serving
            or QueueEntryStatus.Completed ? joinedAtUtc.AddMinutes(1) : (DateTime?)null;
        var startedAtUtc = status is QueueEntryStatus.Serving or QueueEntryStatus.Completed
            ? joinedAtUtc.AddMinutes(2) : (DateTime?)null;
        var completedAtUtc = status == QueueEntryStatus.Completed
            ? joinedAtUtc.AddMinutes(30) : (DateTime?)null;
        var cancelledAtUtc = status == QueueEntryStatus.Cancelled
            ? joinedAtUtc.AddMinutes(3) : (DateTime?)null;
        var updatedAtUtc = useUpdatedAt ? status switch
        {
            QueueEntryStatus.Called => calledAtUtc,
            QueueEntryStatus.Serving => startedAtUtc,
            QueueEntryStatus.Completed => completedAtUtc,
            QueueEntryStatus.Cancelled => cancelledAtUtc,
            QueueEntryStatus.Expired => joinedAtUtc.AddMinutes(10),
            _ => (DateTime?)null
        } : null;
        if (updatedBeforeJoining)
        {
            updatedAtUtc = joinedAtUtc.AddMinutes(-1);
        }
        return new LegacyQueueEntry(Guid.CreateVersion7(), status, joinedAtUtc,
            calledAtUtc, startedAtUtc, completedAtUtc, cancelledAtUtc, updatedAtUtc);
    }

    private static Task<int> InsertLegacyEntryAsync(
        AppDbContext context, LegacyPrincipals principals, LegacyQueueEntry entry) =>
        context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO [ops].[QueueEntries]
            (
                [Id], [TenantId], [EmployeeQueuePolicyId], [EmployeeId], [EmployeeServiceId],
                [CustomerId], [QueueDate], [Period], [QueueNumber], [Status], [JoinedAtUtc],
                [CalledAtUtc], [ServiceStartedAtUtc], [CompletedAtUtc], [CancelledAtUtc],
                [CreatedAt], [UpdatedAt], [IsActive]
            )
            VALUES
            (
                {entry.Id}, {principals.TenantId}, {principals.PolicyId}, {principals.EmployeeId},
                {principals.ServiceId}, {principals.CustomerId}, {DateOnly.FromDateTime(entry.JoinedAtUtc)},
                1, 1, {(int)entry.Status}, {entry.JoinedAtUtc}, {entry.CalledAtUtc},
                {entry.ServiceStartedAtUtc}, {entry.CompletedAtUtc}, {entry.CancelledAtUtc},
                {entry.JoinedAtUtc}, {entry.UpdatedAtUtc}, CAST(1 AS bit)
            );
            """);

    private static async Task AssertCheckConstraintFailureAsync(
        AppDbContext context, FormattableString sql, string expectedConstraint)
    {
        var exception = await Assert.ThrowsAsync<SqlException>(() =>
            context.Database.ExecuteSqlInterpolatedAsync(sql));
        Assert.Equal(547, exception.Number);
        Assert.Contains(expectedConstraint, exception.Message);
    }

    private static string GetCurrentMigration(AppDbContext context) => context.Database
        .GetMigrations()
        .Single(migration => migration.EndsWith(CurrentMigrationSuffix, StringComparison.Ordinal));

    private static Task<int> CountMigrationAsync(string connectionString, string migration) =>
        ExecuteScalarIntAsync(connectionString,
            $"SELECT COUNT(*) FROM [dbo].[__EFMigrationsHistory] WHERE [MigrationId] = N'{migration}';");

    private static Task<int> CountQueueColumnsAsync(string connectionString, bool? nullable = null) =>
        ExecuteScalarIntAsync(connectionString,
            """
            SELECT COUNT(*) FROM sys.columns
            WHERE [object_id] = OBJECT_ID(N'[ops].[QueueEntries]')
                AND [name] IN
                (
                    N'WaitingSinceUtc', N'WindowEndsAtUtc', N'CalledExpiresAtUtc',
                    N'ExpiredAtUtc', N'NoShowAtUtc'
                )
            """ + (nullable.HasValue ? $" AND [is_nullable] = {(nullable.Value ? 1 : 0)};" : ";"));

    private static Task<int> CountLegacyEmployeeIndexAsync(string connectionString) =>
        ExecuteScalarIntAsync(connectionString,
            """
            SELECT COUNT(*) FROM sys.indexes
            WHERE [object_id] = OBJECT_ID(N'[ops].[QueueEntries]')
                AND [name] = N'IX_QueueEntries_TenantId_EmployeeId'
                AND [is_unique] = 0 AND [has_filter] = 0;
            """);

    private static string NormalizePredicate(string sql) => sql
        .Replace(" ", string.Empty, StringComparison.Ordinal)
        .Replace("(", string.Empty, StringComparison.Ordinal)
        .Replace(")", string.Empty, StringComparison.Ordinal);

    private static async Task<int> ExecuteScalarIntAsync(string connectionString, string sql)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static async Task<string?> ExecuteScalarStringAsync(string connectionString, string sql)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        var value = await command.ExecuteScalarAsync();
        return value is null or DBNull ? null : Convert.ToString(value);
    }

    private static async Task AssertNoConstraintViolationsAsync(string connectionString)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("DBCC CHECKCONSTRAINTS WITH ALL_CONSTRAINTS;", connection);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.False(await reader.ReadAsync());
    }

    private static string CreateIsolatedDatabaseConnectionString()
    {
        var connectionString = Environment.GetEnvironmentVariable("AYARLA_TEST_SQLSERVER")
            ?? throw new InvalidOperationException("AYARLA_TEST_SQLSERVER was removed after discovery.");
        var builder = new SqlConnectionStringBuilder(connectionString)
        {
            InitialCatalog = $"Ayarla_QueueMigration_{Guid.NewGuid():N}"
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
        await using var context = CreateContext(connectionString);
        await context.Database.EnsureDeletedAsync();
    }

    private sealed record LegacyPrincipals(
        Guid TenantId, Guid CustomerId, Guid EmployeeId, Guid ServiceId, Guid PolicyId);

    private sealed record LegacyQueueEntry(
        Guid Id, QueueEntryStatus Status, DateTime JoinedAtUtc, DateTime? CalledAtUtc,
        DateTime? ServiceStartedAtUtc, DateTime? CompletedAtUtc, DateTime? CancelledAtUtc,
        DateTime? UpdatedAtUtc);

    private sealed class TestTenantService : ITenantService
    {
        public Guid? GetTenantId() => null;
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ayarla.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CompleteQueueLifecycleIntegrity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (
                    SELECT 1 FROM [ops].[QueueEntries]
                    WHERE [IsActive] = 1 AND [Status] IN (2, 3)
                    GROUP BY [TenantId], [EmployeeId]
                    HAVING COUNT(*) > 1
                )
                    THROW 51021, 'Resolve multiple active queue calls or services for an employee before upgrading.', 1;
                """);

            migrationBuilder.DropIndex(
                name: "IX_QueueEntries_TenantId_EmployeeId",
                schema: "ops",
                table: "QueueEntries");

            migrationBuilder.DropCheckConstraint(
                name: "CK_QueueEntries_Lifecycle",
                schema: "ops",
                table: "QueueEntries");

            migrationBuilder.DropCheckConstraint(
                name: "CK_QueueEntries_Status",
                schema: "ops",
                table: "QueueEntries");

            migrationBuilder.AddColumn<DateTime>(
                name: "CalledExpiresAtUtc",
                schema: "ops",
                table: "QueueEntries",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ExpiredAtUtc",
                schema: "ops",
                table: "QueueEntries",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "NoShowAtUtc",
                schema: "ops",
                table: "QueueEntries",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "WaitingSinceUtc",
                schema: "ops",
                table: "QueueEntries",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "WindowEndsAtUtc",
                schema: "ops",
                table: "QueueEntries",
                type: "datetime2",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE [ops].[QueueEntries]
                SET [WaitingSinceUtc] = [JoinedAtUtc],
                    [CalledExpiresAtUtc] = CASE WHEN [CalledAtUtc] IS NOT NULL
                        THEN DATEADD(MINUTE, 5, [CalledAtUtc]) ELSE NULL END,
                    [ExpiredAtUtc] = CASE WHEN [Status] = 6
                        THEN CASE WHEN [UpdatedAt] > [JoinedAtUtc]
                            THEN [UpdatedAt] ELSE [JoinedAtUtc] END
                        ELSE NULL END;
                """);

            migrationBuilder.AlterColumn<DateTime>(
                name: "WaitingSinceUtc",
                schema: "ops",
                table: "QueueEntries",
                type: "datetime2",
                nullable: false,
                oldClrType: typeof(DateTime),
                oldType: "datetime2",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_QueueEntries_Status_WindowEndsAtUtc_CalledExpiresAtUtc",
                schema: "ops",
                table: "QueueEntries",
                columns: new[] { "Status", "WindowEndsAtUtc", "CalledExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_QueueEntries_TenantId_EmployeeId",
                schema: "ops",
                table: "QueueEntries",
                columns: new[] { "TenantId", "EmployeeId" },
                unique: true,
                filter: "[IsActive] = 1 AND [Status] IN (2, 3)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_QueueEntries_CallDeadline",
                schema: "ops",
                table: "QueueEntries",
                sql: "([CalledAtUtc] IS NULL AND [CalledExpiresAtUtc] IS NULL) OR ([CalledAtUtc] IS NOT NULL AND [CalledExpiresAtUtc] IS NOT NULL AND [CalledExpiresAtUtc] > [CalledAtUtc])");

            migrationBuilder.AddCheckConstraint(
                name: "CK_QueueEntries_Lifecycle",
                schema: "ops",
                table: "QueueEntries",
                sql: "([Status] = 1 AND [CalledAtUtc] IS NULL AND [ServiceStartedAtUtc] IS NULL AND [CompletedAtUtc] IS NULL) OR ([Status] = 2 AND [CalledAtUtc] IS NOT NULL AND [ServiceStartedAtUtc] IS NULL AND [CompletedAtUtc] IS NULL) OR ([Status] = 3 AND [CalledAtUtc] IS NOT NULL AND [ServiceStartedAtUtc] IS NOT NULL AND [CompletedAtUtc] IS NULL) OR ([Status] = 4 AND [CalledAtUtc] IS NOT NULL AND [ServiceStartedAtUtc] IS NOT NULL AND [CompletedAtUtc] IS NOT NULL) OR ([Status] IN (5, 6) AND [ServiceStartedAtUtc] IS NULL AND [CompletedAtUtc] IS NULL) OR ([Status] = 7 AND [CalledAtUtc] IS NOT NULL AND [ServiceStartedAtUtc] IS NULL AND [CompletedAtUtc] IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_QueueEntries_Status",
                schema: "ops",
                table: "QueueEntries",
                sql: "[Status] IN (1, 2, 3, 4, 5, 6, 7)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_QueueEntries_TerminalTime",
                schema: "ops",
                table: "QueueEntries",
                sql: "(([Status] = 6 AND [ExpiredAtUtc] IS NOT NULL AND [ExpiredAtUtc] >= [JoinedAtUtc]) OR ([Status] <> 6 AND [ExpiredAtUtc] IS NULL)) AND (([Status] = 7 AND [NoShowAtUtc] IS NOT NULL AND [NoShowAtUtc] >= [CalledAtUtc]) OR ([Status] <> 7 AND [NoShowAtUtc] IS NULL))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_QueueEntries_Window",
                schema: "ops",
                table: "QueueEntries",
                sql: "[WaitingSinceUtc] >= [JoinedAtUtc] AND ([WindowEndsAtUtc] IS NULL OR [WindowEndsAtUtc] > [JoinedAtUtc])");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [ops].[QueueEntries] WHERE [Status] = 7)
                    THROW 51022, 'Queue rollback is blocked while NoShow records exist; preserve or explicitly migrate these records first.', 1;
                """);

            migrationBuilder.DropIndex(
                name: "IX_QueueEntries_Status_WindowEndsAtUtc_CalledExpiresAtUtc",
                schema: "ops",
                table: "QueueEntries");

            migrationBuilder.DropIndex(
                name: "IX_QueueEntries_TenantId_EmployeeId",
                schema: "ops",
                table: "QueueEntries");

            migrationBuilder.DropCheckConstraint(
                name: "CK_QueueEntries_CallDeadline",
                schema: "ops",
                table: "QueueEntries");

            migrationBuilder.DropCheckConstraint(
                name: "CK_QueueEntries_Lifecycle",
                schema: "ops",
                table: "QueueEntries");

            migrationBuilder.DropCheckConstraint(
                name: "CK_QueueEntries_Status",
                schema: "ops",
                table: "QueueEntries");

            migrationBuilder.DropCheckConstraint(
                name: "CK_QueueEntries_TerminalTime",
                schema: "ops",
                table: "QueueEntries");

            migrationBuilder.DropCheckConstraint(
                name: "CK_QueueEntries_Window",
                schema: "ops",
                table: "QueueEntries");

            migrationBuilder.DropColumn(
                name: "CalledExpiresAtUtc",
                schema: "ops",
                table: "QueueEntries");

            migrationBuilder.DropColumn(
                name: "ExpiredAtUtc",
                schema: "ops",
                table: "QueueEntries");

            migrationBuilder.DropColumn(
                name: "NoShowAtUtc",
                schema: "ops",
                table: "QueueEntries");

            migrationBuilder.DropColumn(
                name: "WaitingSinceUtc",
                schema: "ops",
                table: "QueueEntries");

            migrationBuilder.DropColumn(
                name: "WindowEndsAtUtc",
                schema: "ops",
                table: "QueueEntries");

            migrationBuilder.CreateIndex(
                name: "IX_QueueEntries_TenantId_EmployeeId",
                schema: "ops",
                table: "QueueEntries",
                columns: new[] { "TenantId", "EmployeeId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_QueueEntries_Lifecycle",
                schema: "ops",
                table: "QueueEntries",
                sql: "([Status] = 1 AND [CalledAtUtc] IS NULL AND [ServiceStartedAtUtc] IS NULL AND [CompletedAtUtc] IS NULL) OR ([Status] = 2 AND [CalledAtUtc] IS NOT NULL AND [ServiceStartedAtUtc] IS NULL AND [CompletedAtUtc] IS NULL) OR ([Status] = 3 AND [CalledAtUtc] IS NOT NULL AND [ServiceStartedAtUtc] IS NOT NULL AND [CompletedAtUtc] IS NULL) OR ([Status] = 4 AND [CalledAtUtc] IS NOT NULL AND [ServiceStartedAtUtc] IS NOT NULL AND [CompletedAtUtc] IS NOT NULL) OR ([Status] IN (5, 6) AND [ServiceStartedAtUtc] IS NULL AND [CompletedAtUtc] IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_QueueEntries_Status",
                schema: "ops",
                table: "QueueEntries",
                sql: "[Status] IN (1, 2, 3, 4, 5, 6)");
        }
    }
}

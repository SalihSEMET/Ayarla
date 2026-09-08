using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ayarla.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CompleteAppointmentLifecycleIntegrity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                IF EXISTS
                (
                    SELECT 1
                    FROM [ops].[Appointments]
                    WHERE [Status] NOT IN (1, 2, 3, 4, 5)
                )
                BEGIN
                    ;THROW 51001, 'Appointment lifecycle migration requires legacy appointment statuses 1 through 5.', 1;
                END;

                IF EXISTS
                (
                    SELECT 1
                    FROM [ops].[Appointments]
                    WHERE [StartAtUtc] < [CreatedAt]
                )
                BEGIN
                    ;THROW 51002, 'Appointment lifecycle migration cannot backfill an approval deadline when the appointment starts before it was created.', 1;
                END;

                IF EXISTS
                (
                    SELECT 1
                    FROM [ops].[Appointments]
                    WHERE [CreatedAt] > DATEADD(
                        MINUTE,
                        -720,
                        CAST('9999-12-31T23:59:59.9999999' AS datetime2(7)))
                )
                BEGIN
                    ;THROW 51003, 'Appointment lifecycle migration cannot safely calculate the legacy approval deadline because the creation timestamp would overflow.', 1;
                END;

                IF EXISTS
                (
                    SELECT 1
                    FROM [ops].[EmployeeSchedules]
                    WHERE [EndsAt] <= [StartsAt]
                )
                BEGIN
                    ;THROW 51004, 'Appointment lifecycle migration found an employee schedule whose end is not after its start.', 1;
                END;

                IF EXISTS
                (
                    SELECT 1
                    FROM [ops].[EmployeeSchedules]
                    WHERE [IsActive] = CAST(1 AS bit)
                    GROUP BY [TenantId], [EmployeeId], [WorkDate], [StartsAt]
                    HAVING COUNT_BIG(*) > 1
                )
                BEGIN
                    ;THROW 51005, 'Appointment lifecycle migration found duplicate active employee schedule starts.', 1;
                END;
                """);

            migrationBuilder.DropIndex(
                name: "IX_EmployeeSchedules_TenantId_EmployeeId_WorkDate_StartsAt",
                schema: "ops",
                table: "EmployeeSchedules");

            migrationBuilder.DropIndex(
                name: "IX_Appointments_CustomerId",
                schema: "ops",
                table: "Appointments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Appointments_Status",
                schema: "ops",
                table: "Appointments");

            migrationBuilder.AddColumn<long>(
                name: "AppointmentBookingRevision",
                schema: "dbo",
                table: "Users",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovalDeadlineAtUtc",
                schema: "ops",
                table: "Appointments",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "BookingRequestId",
                schema: "ops",
                table: "Appointments",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "StatusChangedAtUtc",
                schema: "ops",
                table: "Appointments",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "StatusReason",
                schema: "ops",
                table: "Appointments",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StatusReasonNote",
                schema: "ops",
                table: "Appointments",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE [ops].[Appointments]
                SET
                    [ApprovalDeadlineAtUtc] =
                        CASE
                            WHEN DATEADD(MINUTE, 720, [CreatedAt]) <= [StartAtUtc]
                                THEN DATEADD(MINUTE, 720, [CreatedAt])
                            ELSE [StartAtUtc]
                        END,
                    [StatusChangedAtUtc] =
                        CASE
                            WHEN [UpdatedAt] IS NULL OR [UpdatedAt] < [CreatedAt]
                                THEN [CreatedAt]
                            ELSE [UpdatedAt]
                        END,
                    [StatusReason] = 12,
                    [StatusReasonNote] = NULL;

                UPDATE reminder
                SET
                    reminder.[Status] = 5,
                    reminder.[BackgroundJobId] = NULL,
                    reminder.[LastError] = NULL,
                    reminder.[UpdatedAt] = SYSUTCDATETIME()
                FROM [ops].[AppointmentReminders] AS reminder
                INNER JOIN [ops].[Appointments] AS appointment
                    ON appointment.[TenantId] = reminder.[TenantId]
                    AND appointment.[Id] = reminder.[AppointmentId]
                WHERE appointment.[Status] = 1
                    AND reminder.[Status] <> 3;
                """);

            migrationBuilder.AlterColumn<DateTime>(
                name: "ApprovalDeadlineAtUtc",
                schema: "ops",
                table: "Appointments",
                type: "datetime2",
                nullable: false,
                oldClrType: typeof(DateTime),
                oldType: "datetime2",
                oldNullable: true);

            migrationBuilder.AlterColumn<DateTime>(
                name: "StatusChangedAtUtc",
                schema: "ops",
                table: "Appointments",
                type: "datetime2",
                nullable: false,
                oldClrType: typeof(DateTime),
                oldType: "datetime2",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "StatusReason",
                schema: "ops",
                table: "Appointments",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.CreateTable(
                name: "AppointmentStatusHistories",
                schema: "ops",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AppointmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FromStatus = table.Column<int>(type: "int", nullable: true),
                    ToStatus = table.Column<int>(type: "int", nullable: false),
                    ActorType = table.Column<int>(type: "int", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Reason = table.Column<int>(type: "int", nullable: false),
                    ReasonNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ChangedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppointmentStatusHistories", x => x.Id);
                    table.CheckConstraint("CK_AppointmentStatusHistories_Actor", "[ActorType] IN (1, 2, 3, 4) AND (([ActorType] = 1 AND [ActorUserId] IS NULL) OR ([ActorType] <> 1 AND [ActorUserId] IS NOT NULL))");
                    table.CheckConstraint("CK_AppointmentStatusHistories_Reason", "[Reason] = 12 OR ([FromStatus] IS NULL AND [ToStatus] = 1 AND [Reason] = 1) OR ([ToStatus] = 2 AND [Reason] = 2) OR ([ToStatus] = 3 AND [Reason] = 8) OR ([ToStatus] = 4 AND [Reason] IN (3, 4, 5, 11)) OR ([ToStatus] = 5 AND [Reason] IN (9, 10)) OR ([ToStatus] = 6 AND [Reason] = 6) OR ([ToStatus] = 7 AND [Reason] = 7)");
                    table.CheckConstraint("CK_AppointmentStatusHistories_ReasonNote", "([Reason] IN (3, 4, 5, 9) AND NULLIF(LTRIM(RTRIM([ReasonNote])), '') IS NOT NULL) OR [Reason] NOT IN (3, 4, 5, 9)");
                    table.CheckConstraint("CK_AppointmentStatusHistories_Status", "([FromStatus] IS NULL OR [FromStatus] IN (1, 2, 3, 4, 5, 6, 7)) AND [ToStatus] IN (1, 2, 3, 4, 5, 6, 7) AND ([FromStatus] IS NULL OR [FromStatus] <> [ToStatus])");
                    table.ForeignKey(
                        name: "FK_AppointmentStatusHistories_Appointments_TenantId_AppointmentId",
                        columns: x => new { x.TenantId, x.AppointmentId },
                        principalSchema: "ops",
                        principalTable: "Appointments",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AppointmentStatusHistories_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "dbo",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AppointmentStatusHistories_Users_ActorUserId",
                        column: x => x.ActorUserId,
                        principalSchema: "dbo",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SecurityAuditEvents",
                schema: "ops",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventType = table.Column<int>(type: "int", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TargetEntityType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    TargetEntityId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReasonCode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Summary = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SecurityAuditEvents", x => x.Id);
                    table.CheckConstraint("CK_SecurityAuditEvents_EventType", "[EventType] IN (1, 2)");
                    table.CheckConstraint("CK_SecurityAuditEvents_ReasonCode", "LEN([ReasonCode]) BETWEEN 1 AND 100");
                    table.CheckConstraint("CK_SecurityAuditEvents_Summary", "LEN([Summary]) BETWEEN 1 AND 500");
                    table.CheckConstraint("CK_SecurityAuditEvents_TargetEntityType", "LEN([TargetEntityType]) BETWEEN 1 AND 100");
                    table.ForeignKey(
                        name: "FK_SecurityAuditEvents_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "dbo",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SecurityAuditEvents_Users_ActorUserId",
                        column: x => x.ActorUserId,
                        principalSchema: "dbo",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.Sql(
                """
                INSERT INTO [ops].[AppointmentStatusHistories]
                (
                    [TenantId],
                    [AppointmentId],
                    [FromStatus],
                    [ToStatus],
                    [ActorType],
                    [ActorUserId],
                    [Reason],
                    [ReasonNote],
                    [ChangedAtUtc]
                )
                SELECT
                    appointment.[TenantId],
                    appointment.[Id],
                    NULL,
                    appointment.[Status],
                    1,
                    NULL,
                    12,
                    NULL,
                    appointment.[StatusChangedAtUtc]
                FROM [ops].[Appointments] AS appointment
                WHERE NOT EXISTS
                (
                    SELECT 1
                    FROM [ops].[AppointmentStatusHistories] AS history
                    WHERE history.[TenantId] = appointment.[TenantId]
                        AND history.[AppointmentId] = appointment.[Id]
                );
                """);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeSchedules_TenantId_EmployeeId_WorkDate_StartsAt",
                schema: "ops",
                table: "EmployeeSchedules",
                columns: new[] { "TenantId", "EmployeeId", "WorkDate", "StartsAt" },
                unique: true,
                filter: "[IsActive] = 1");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EmployeeSchedules_TimeRange",
                schema: "ops",
                table: "EmployeeSchedules",
                sql: "[EndsAt] > [StartsAt]");

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_CustomerId_BookingRequestId",
                schema: "ops",
                table: "Appointments",
                columns: new[] { "CustomerId", "BookingRequestId" },
                unique: true,
                filter: "[BookingRequestId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_CustomerId_StartAtUtc",
                schema: "ops",
                table: "Appointments",
                columns: new[] { "CustomerId", "StartAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_Status_ApprovalDeadlineAtUtc",
                schema: "ops",
                table: "Appointments",
                columns: new[] { "Status", "ApprovalDeadlineAtUtc" },
                filter: "[IsActive] = 1 AND [Status] = 1");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Appointments_ApprovalDeadline",
                schema: "ops",
                table: "Appointments",
                sql: "[ApprovalDeadlineAtUtc] >= [CreatedAt] AND [ApprovalDeadlineAtUtc] <= [StartAtUtc]");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Appointments_Status",
                schema: "ops",
                table: "Appointments",
                sql: "[Status] IN (1, 2, 3, 4, 5, 6, 7)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Appointments_StatusChangedAt",
                schema: "ops",
                table: "Appointments",
                sql: "[StatusChangedAtUtc] >= [CreatedAt]");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Appointments_StatusReason",
                schema: "ops",
                table: "Appointments",
                sql: "[StatusReason] = 12 OR ([Status] = 1 AND [StatusReason] = 1) OR ([Status] = 2 AND [StatusReason] = 2) OR ([Status] = 3 AND [StatusReason] = 8) OR ([Status] = 4 AND [StatusReason] IN (3, 4, 5, 11)) OR ([Status] = 5 AND [StatusReason] IN (9, 10)) OR ([Status] = 6 AND [StatusReason] = 6) OR ([Status] = 7 AND [StatusReason] = 7)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Appointments_StatusReasonNote",
                schema: "ops",
                table: "Appointments",
                sql: "([StatusReason] IN (3, 4, 5, 9) AND NULLIF(LTRIM(RTRIM([StatusReasonNote])), '') IS NOT NULL) OR [StatusReason] NOT IN (3, 4, 5, 9)");

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentStatusHistories_ActorUserId_ChangedAtUtc",
                schema: "ops",
                table: "AppointmentStatusHistories",
                columns: new[] { "ActorUserId", "ChangedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentStatusHistories_TenantId_AppointmentId_ChangedAtUtc_Id",
                schema: "ops",
                table: "AppointmentStatusHistories",
                columns: new[] { "TenantId", "AppointmentId", "ChangedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_SecurityAuditEvents_ActorUserId",
                schema: "ops",
                table: "SecurityAuditEvents",
                column: "ActorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_SecurityAuditEvents_TenantId_EventType_OccurredAtUtc",
                schema: "ops",
                table: "SecurityAuditEvents",
                columns: new[] { "TenantId", "EventType", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SecurityAuditEvents_TenantId_TargetEntityType_TargetEntityId_OccurredAtUtc",
                schema: "ops",
                table: "SecurityAuditEvents",
                columns: new[] { "TenantId", "TargetEntityType", "TargetEntityId", "OccurredAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                IF EXISTS
                (
                    SELECT 1
                    FROM [ops].[Appointments]
                    WHERE [Status] NOT IN (1, 2, 3, 4, 5)
                )
                BEGIN
                    ;THROW 51011, 'Appointment lifecycle migration cannot be reverted while checked-in or in-progress appointments exist.', 1;
                END;

                IF EXISTS
                (
                    SELECT 1
                    FROM [ops].[EmployeeSchedules]
                    GROUP BY [TenantId], [EmployeeId], [WorkDate], [StartsAt]
                    HAVING COUNT_BIG(*) > 1
                )
                BEGIN
                    ;THROW 51012, 'Appointment lifecycle migration cannot restore the unfiltered schedule index while duplicate inactive or active schedule starts exist.', 1;
                END;
                """);

            migrationBuilder.DropTable(
                name: "AppointmentStatusHistories",
                schema: "ops");

            migrationBuilder.DropTable(
                name: "SecurityAuditEvents",
                schema: "ops");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeSchedules_TenantId_EmployeeId_WorkDate_StartsAt",
                schema: "ops",
                table: "EmployeeSchedules");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EmployeeSchedules_TimeRange",
                schema: "ops",
                table: "EmployeeSchedules");

            migrationBuilder.DropIndex(
                name: "IX_Appointments_CustomerId_BookingRequestId",
                schema: "ops",
                table: "Appointments");

            migrationBuilder.DropIndex(
                name: "IX_Appointments_CustomerId_StartAtUtc",
                schema: "ops",
                table: "Appointments");

            migrationBuilder.DropIndex(
                name: "IX_Appointments_Status_ApprovalDeadlineAtUtc",
                schema: "ops",
                table: "Appointments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Appointments_ApprovalDeadline",
                schema: "ops",
                table: "Appointments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Appointments_Status",
                schema: "ops",
                table: "Appointments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Appointments_StatusChangedAt",
                schema: "ops",
                table: "Appointments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Appointments_StatusReason",
                schema: "ops",
                table: "Appointments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Appointments_StatusReasonNote",
                schema: "ops",
                table: "Appointments");

            migrationBuilder.DropColumn(
                name: "AppointmentBookingRevision",
                schema: "dbo",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "ApprovalDeadlineAtUtc",
                schema: "ops",
                table: "Appointments");

            migrationBuilder.DropColumn(
                name: "BookingRequestId",
                schema: "ops",
                table: "Appointments");

            migrationBuilder.DropColumn(
                name: "StatusChangedAtUtc",
                schema: "ops",
                table: "Appointments");

            migrationBuilder.DropColumn(
                name: "StatusReason",
                schema: "ops",
                table: "Appointments");

            migrationBuilder.DropColumn(
                name: "StatusReasonNote",
                schema: "ops",
                table: "Appointments");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeSchedules_TenantId_EmployeeId_WorkDate_StartsAt",
                schema: "ops",
                table: "EmployeeSchedules",
                columns: new[] { "TenantId", "EmployeeId", "WorkDate", "StartsAt" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_CustomerId",
                schema: "ops",
                table: "Appointments",
                column: "CustomerId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Appointments_Status",
                schema: "ops",
                table: "Appointments",
                sql: "[Status] IN (1, 2, 3, 4, 5)");
        }
    }
}

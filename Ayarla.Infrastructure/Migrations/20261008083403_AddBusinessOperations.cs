using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ayarla.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddBusinessOperations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_AppointmentStatusHistories_Reason",
                schema: "ops",
                table: "AppointmentStatusHistories");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Appointments_StatusReason",
                schema: "ops",
                table: "Appointments");

            migrationBuilder.DropIndex(
                name: "IX_AppointmentReminders_TenantId_AppointmentId_Type",
                schema: "ops",
                table: "AppointmentReminders");

            migrationBuilder.AddColumn<int>(
                name: "OperationPermissions",
                schema: "ops",
                table: "Employees",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "LastRescheduleRequestId",
                schema: "ops",
                table: "Appointments",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "AppointmentStartAtUtc",
                schema: "ops",
                table: "AppointmentReminders",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<Guid>(
                name: "ScheduleRevision",
                schema: "ops",
                table: "AppointmentReminders",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            // Preserve existing reminder schedules; DateTime.MinValue is not a valid snapshot.
            migrationBuilder.Sql("""
                UPDATE r SET r.AppointmentStartAtUtc = a.StartAtUtc
                FROM ops.AppointmentReminders r
                INNER JOIN ops.Appointments a ON a.TenantId = r.TenantId AND a.Id = r.AppointmentId;
                """);

            migrationBuilder.CreateTable(
                name: "AppointmentMoves",
                schema: "ops",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AppointmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ByCustomer = table.Column<bool>(type: "bit", nullable: false),
                    PreviousStartAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    NewStartAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppointmentMoves", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AppointmentMoves_Appointments_TenantId_AppointmentId",
                        columns: x => new { x.TenantId, x.AppointmentId },
                        principalSchema: "ops",
                        principalTable: "Appointments",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AppointmentMoves_Users_ActorUserId",
                        column: x => x.ActorUserId,
                        principalSchema: "dbo",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AvailabilityExceptions",
                schema: "ops",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    StartsAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EndsAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AvailabilityExceptions", x => x.Id);
                    table.CheckConstraint("CK_AvailabilityExceptions_Scope", "([Kind] IN (1,2) AND [EmployeeId] IS NOT NULL) OR ([Kind] = 3 AND [EmployeeId] IS NULL)");
                    table.CheckConstraint("CK_AvailabilityExceptions_Window", "[StartsAtUtc] < [EndsAtUtc]");
                    table.ForeignKey(
                        name: "FK_AvailabilityExceptions_Employees_TenantId_EmployeeId",
                        columns: x => new { x.TenantId, x.EmployeeId },
                        principalSchema: "ops",
                        principalTable: "Employees",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AvailabilityExceptions_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "dbo",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WeeklyScheduleTemplates",
                schema: "ops",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WeeklyScheduleTemplates", x => x.Id);
                    table.UniqueConstraint("AK_WeeklyScheduleTemplates_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_WeeklyScheduleTemplates_Employees_TenantId_EmployeeId",
                        columns: x => new { x.TenantId, x.EmployeeId },
                        principalSchema: "ops",
                        principalTable: "Employees",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WeeklyScheduleDays",
                schema: "ops",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TemplateId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DayOfWeek = table.Column<int>(type: "int", nullable: false),
                    StartsAt = table.Column<TimeOnly>(type: "time", nullable: false),
                    EndsAt = table.Column<TimeOnly>(type: "time", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WeeklyScheduleDays", x => x.Id);
                    table.CheckConstraint("CK_WeeklyScheduleDays_Window", "[DayOfWeek] BETWEEN 0 AND 6 AND [StartsAt] < [EndsAt]");
                    table.ForeignKey(
                        name: "FK_WeeklyScheduleDays_WeeklyScheduleTemplates_TenantId_TemplateId",
                        columns: x => new { x.TenantId, x.TemplateId },
                        principalSchema: "ops",
                        principalTable: "WeeklyScheduleTemplates",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Employees_OperationPermissions",
                schema: "ops",
                table: "Employees",
                sql: "[OperationPermissions] BETWEEN 0 AND 15");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AppointmentStatusHistories_Reason",
                schema: "ops",
                table: "AppointmentStatusHistories",
                sql: "[Reason] = 12 OR ([FromStatus] IS NULL AND [ToStatus] = 1 AND [Reason] = 1) OR ([FromStatus] = 2 AND [ToStatus] = 1 AND [Reason] = 13) OR ([ToStatus] = 2 AND [Reason] = 2) OR ([ToStatus] = 3 AND [Reason] = 8) OR ([ToStatus] = 4 AND [Reason] IN (3, 4, 5, 11)) OR ([ToStatus] = 5 AND [Reason] IN (9, 10)) OR ([ToStatus] = 6 AND [Reason] = 6) OR ([ToStatus] = 7 AND [Reason] = 7)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Appointments_StatusReason",
                schema: "ops",
                table: "Appointments",
                sql: "[StatusReason] = 12 OR ([Status] = 1 AND [StatusReason] IN (1, 13)) OR ([Status] = 2 AND [StatusReason] = 2) OR ([Status] = 3 AND [StatusReason] = 8) OR ([Status] = 4 AND [StatusReason] IN (3, 4, 5, 11)) OR ([Status] = 5 AND [StatusReason] IN (9, 10)) OR ([Status] = 6 AND [StatusReason] = 6) OR ([Status] = 7 AND [StatusReason] = 7)");

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentReminders_TenantId_AppointmentId_Type_ScheduleRevision",
                schema: "ops",
                table: "AppointmentReminders",
                columns: new[] { "TenantId", "AppointmentId", "Type", "ScheduleRevision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentMoves_ActorUserId",
                schema: "ops",
                table: "AppointmentMoves",
                column: "ActorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentMoves_TenantId_AppointmentId_RequestId",
                schema: "ops",
                table: "AppointmentMoves",
                columns: new[] { "TenantId", "AppointmentId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AvailabilityExceptions_TenantId_EmployeeId",
                schema: "ops",
                table: "AvailabilityExceptions",
                columns: new[] { "TenantId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_AvailabilityExceptions_TenantId_StartsAtUtc_EndsAtUtc",
                schema: "ops",
                table: "AvailabilityExceptions",
                columns: new[] { "TenantId", "StartsAtUtc", "EndsAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_WeeklyScheduleDays_TenantId_TemplateId",
                schema: "ops",
                table: "WeeklyScheduleDays",
                columns: new[] { "TenantId", "TemplateId" });

            migrationBuilder.CreateIndex(
                name: "IX_WeeklyScheduleTemplates_TenantId_EmployeeId",
                schema: "ops",
                table: "WeeklyScheduleTemplates",
                columns: new[] { "TenantId", "EmployeeId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // A downgrade cannot represent operational data or multiple reminder revisions.
            // Refuse it instead of deleting audit records or silently narrowing permissions.
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM ops.AppointmentMoves)
                OR EXISTS (SELECT 1 FROM ops.AvailabilityExceptions)
                OR EXISTS (SELECT 1 FROM ops.WeeklyScheduleTemplates)
                OR EXISTS (SELECT 1 FROM ops.Employees WHERE OperationPermissions <> 0)
                OR EXISTS (SELECT 1 FROM ops.AppointmentReminders WHERE ScheduleRevision <> '00000000-0000-0000-0000-000000000000')
                THROW 50001, 'Business operations data exists. Use a reviewed roll-forward migration or restore a verified backup.', 1;
                """);
            migrationBuilder.DropTable(
                name: "AppointmentMoves",
                schema: "ops");

            migrationBuilder.DropTable(
                name: "AvailabilityExceptions",
                schema: "ops");

            migrationBuilder.DropTable(
                name: "WeeklyScheduleDays",
                schema: "ops");

            migrationBuilder.DropTable(
                name: "WeeklyScheduleTemplates",
                schema: "ops");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Employees_OperationPermissions",
                schema: "ops",
                table: "Employees");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AppointmentStatusHistories_Reason",
                schema: "ops",
                table: "AppointmentStatusHistories");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Appointments_StatusReason",
                schema: "ops",
                table: "Appointments");

            migrationBuilder.DropIndex(
                name: "IX_AppointmentReminders_TenantId_AppointmentId_Type_ScheduleRevision",
                schema: "ops",
                table: "AppointmentReminders");

            migrationBuilder.DropColumn(
                name: "OperationPermissions",
                schema: "ops",
                table: "Employees");

            migrationBuilder.DropColumn(
                name: "LastRescheduleRequestId",
                schema: "ops",
                table: "Appointments");

            migrationBuilder.DropColumn(
                name: "AppointmentStartAtUtc",
                schema: "ops",
                table: "AppointmentReminders");

            migrationBuilder.DropColumn(
                name: "ScheduleRevision",
                schema: "ops",
                table: "AppointmentReminders");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AppointmentStatusHistories_Reason",
                schema: "ops",
                table: "AppointmentStatusHistories",
                sql: "[Reason] = 12 OR ([FromStatus] IS NULL AND [ToStatus] = 1 AND [Reason] = 1) OR ([ToStatus] = 2 AND [Reason] = 2) OR ([ToStatus] = 3 AND [Reason] = 8) OR ([ToStatus] = 4 AND [Reason] IN (3, 4, 5, 11)) OR ([ToStatus] = 5 AND [Reason] IN (9, 10)) OR ([ToStatus] = 6 AND [Reason] = 6) OR ([ToStatus] = 7 AND [Reason] = 7)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Appointments_StatusReason",
                schema: "ops",
                table: "Appointments",
                sql: "[StatusReason] = 12 OR ([Status] = 1 AND [StatusReason] = 1) OR ([Status] = 2 AND [StatusReason] = 2) OR ([Status] = 3 AND [StatusReason] = 8) OR ([Status] = 4 AND [StatusReason] IN (3, 4, 5, 11)) OR ([Status] = 5 AND [StatusReason] IN (9, 10)) OR ([Status] = 6 AND [StatusReason] = 6) OR ([Status] = 7 AND [StatusReason] = 7)");

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentReminders_TenantId_AppointmentId_Type",
                schema: "ops",
                table: "AppointmentReminders",
                columns: new[] { "TenantId", "AppointmentId", "Type" },
                unique: true);
        }
    }
}

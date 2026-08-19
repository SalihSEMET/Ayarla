using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ayarla.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddConcurrencySafeBookingCore : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EmployeeShiftLogs",
                schema: "ops");

            migrationBuilder.RenameColumn(
                name: "StartTime",
                schema: "ops",
                table: "Appointments",
                newName: "StartAtUtc");

            migrationBuilder.RenameColumn(
                name: "EndTime",
                schema: "ops",
                table: "Appointments",
                newName: "ReservedUntilUtc");

            migrationBuilder.RenameIndex(
                name: "IX_Appointments_TenantId_EmployeeId_StartTime",
                schema: "ops",
                table: "Appointments",
                newName: "IX_Appointments_TenantId_EmployeeId_StartAtUtc");

            migrationBuilder.RenameIndex(
                name: "IX_Appointments_TenantId_CustomerId_StartTime",
                schema: "ops",
                table: "Appointments",
                newName: "IX_Appointments_TenantId_CustomerId_StartAtUtc");

            migrationBuilder.AddColumn<string>(
                name: "TimeZoneId",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "Europe/Istanbul");

            migrationBuilder.AlterColumn<string>(
                name: "CustomerNote",
                schema: "ops",
                table: "Appointments",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)",
                oldNullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "EndAtUtc",
                schema: "ops",
                table: "Appointments",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.CreateTable(
                name: "EmployeeSchedules",
                schema: "ops",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WorkDate = table.Column<DateOnly>(type: "date", nullable: false),
                    StartsAt = table.Column<TimeOnly>(type: "time", nullable: false),
                    EndsAt = table.Column<TimeOnly>(type: "time", nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeSchedules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmployeeSchedules_Employees_TenantId_EmployeeId",
                        columns: x => new { x.TenantId, x.EmployeeId },
                        principalSchema: "ops",
                        principalTable: "Employees",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmployeeSchedules_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "dbo",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Appointments_Status",
                schema: "ops",
                table: "Appointments",
                sql: "[Status] IN (1, 2, 3, 4, 5)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Appointments_TimeRange",
                schema: "ops",
                table: "Appointments",
                sql: "[EndAtUtc] > [StartAtUtc] AND [ReservedUntilUtc] >= [EndAtUtc]");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Appointments_TotalPrice",
                schema: "ops",
                table: "Appointments",
                sql: "[TotalPrice] >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeSchedules_TenantId_EmployeeId_WorkDate_StartsAt",
                schema: "ops",
                table: "EmployeeSchedules",
                columns: new[] { "TenantId", "EmployeeId", "WorkDate", "StartsAt" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EmployeeSchedules",
                schema: "ops");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Appointments_Status",
                schema: "ops",
                table: "Appointments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Appointments_TimeRange",
                schema: "ops",
                table: "Appointments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Appointments_TotalPrice",
                schema: "ops",
                table: "Appointments");

            migrationBuilder.DropColumn(
                name: "TimeZoneId",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "EndAtUtc",
                schema: "ops",
                table: "Appointments");

            migrationBuilder.RenameColumn(
                name: "StartAtUtc",
                schema: "ops",
                table: "Appointments",
                newName: "StartTime");

            migrationBuilder.RenameColumn(
                name: "ReservedUntilUtc",
                schema: "ops",
                table: "Appointments",
                newName: "EndTime");

            migrationBuilder.RenameIndex(
                name: "IX_Appointments_TenantId_EmployeeId_StartAtUtc",
                schema: "ops",
                table: "Appointments",
                newName: "IX_Appointments_TenantId_EmployeeId_StartTime");

            migrationBuilder.RenameIndex(
                name: "IX_Appointments_TenantId_CustomerId_StartAtUtc",
                schema: "ops",
                table: "Appointments",
                newName: "IX_Appointments_TenantId_CustomerId_StartTime");

            migrationBuilder.AlterColumn<string>(
                name: "CustomerNote",
                schema: "ops",
                table: "Appointments",
                type: "nvarchar(max)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(1000)",
                oldMaxLength: 1000,
                oldNullable: true);

            migrationBuilder.CreateTable(
                name: "EmployeeShiftLogs",
                schema: "ops",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EndTime = table.Column<TimeSpan>(type: "time", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ShiftDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    StartTime = table.Column<TimeSpan>(type: "time", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeShiftLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmployeeShiftLogs_Employees_TenantId_EmployeeId",
                        columns: x => new { x.TenantId, x.EmployeeId },
                        principalSchema: "ops",
                        principalTable: "Employees",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmployeeShiftLogs_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "dbo",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeShiftLogs_TenantId_EmployeeId_ShiftDate",
                schema: "ops",
                table: "EmployeeShiftLogs",
                columns: new[] { "TenantId", "EmployeeId", "ShiftDate" });
        }
    }
}

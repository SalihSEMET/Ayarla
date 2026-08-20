using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ayarla.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSecureAttendanceTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "AttendanceRevision",
                schema: "ops",
                table: "Employees",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateTable(
                name: "AttendanceShifts",
                schema: "ops",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CheckedInAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CheckedOutAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttendanceShifts", x => x.Id);
                    table.UniqueConstraint("AK_AttendanceShifts_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_AttendanceShifts_TimeRange", "[CheckedOutAtUtc] IS NULL OR [CheckedOutAtUtc] > [CheckedInAtUtc]");
                    table.ForeignKey(
                        name: "FK_AttendanceShifts_Employees_TenantId_EmployeeId",
                        columns: x => new { x.TenantId, x.EmployeeId },
                        principalSchema: "ops",
                        principalTable: "Employees",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AttendanceShifts_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "dbo",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AttendanceScans",
                schema: "ops",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AttendanceShiftId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TokenId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Action = table.Column<int>(type: "int", nullable: false),
                    ScannedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttendanceScans", x => x.Id);
                    table.CheckConstraint("CK_AttendanceScans_Action", "[Action] IN (1, 2)");
                    table.ForeignKey(
                        name: "FK_AttendanceScans_AttendanceShifts_TenantId_AttendanceShiftId",
                        columns: x => new { x.TenantId, x.AttendanceShiftId },
                        principalSchema: "ops",
                        principalTable: "AttendanceShifts",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AttendanceScans_Employees_TenantId_EmployeeId",
                        columns: x => new { x.TenantId, x.EmployeeId },
                        principalSchema: "ops",
                        principalTable: "Employees",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AttendanceScans_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "dbo",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceScans_TenantId_AttendanceShiftId",
                schema: "ops",
                table: "AttendanceScans",
                columns: new[] { "TenantId", "AttendanceShiftId" });

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceScans_TenantId_EmployeeId_TokenId",
                schema: "ops",
                table: "AttendanceScans",
                columns: new[] { "TenantId", "EmployeeId", "TokenId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceShifts_TenantId_EmployeeId",
                schema: "ops",
                table: "AttendanceShifts",
                columns: new[] { "TenantId", "EmployeeId" },
                unique: true,
                filter: "[CheckedOutAtUtc] IS NULL AND [IsActive] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceShifts_TenantId_EmployeeId_CheckedInAtUtc",
                schema: "ops",
                table: "AttendanceShifts",
                columns: new[] { "TenantId", "EmployeeId", "CheckedInAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AttendanceScans",
                schema: "ops");

            migrationBuilder.DropTable(
                name: "AttendanceShifts",
                schema: "ops");

            migrationBuilder.DropColumn(
                name: "AttendanceRevision",
                schema: "ops",
                table: "Employees");
        }
    }
}

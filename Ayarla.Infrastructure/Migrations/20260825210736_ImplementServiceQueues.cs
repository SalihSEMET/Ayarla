using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ayarla.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ImplementServiceQueues : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EmployeeQueuePolicies",
                schema: "ops",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeServiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CapacityMode = table.Column<int>(type: "int", nullable: false),
                    DailyQuota = table.Column<int>(type: "int", nullable: true),
                    MorningQuota = table.Column<int>(type: "int", nullable: true),
                    AfternoonQuota = table.Column<int>(type: "int", nullable: true),
                    AfternoonStartsAt = table.Column<TimeOnly>(type: "time", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeQueuePolicies", x => x.Id);
                    table.UniqueConstraint("AK_EmployeeQueuePolicies_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_EmployeeQueuePolicies_Capacity", "([CapacityMode] = 1 AND [DailyQuota] BETWEEN 1 AND 1000 AND [MorningQuota] IS NULL AND [AfternoonQuota] IS NULL AND [AfternoonStartsAt] IS NULL) OR ([CapacityMode] = 2 AND [DailyQuota] IS NULL AND [MorningQuota] BETWEEN 1 AND 1000 AND [AfternoonQuota] BETWEEN 1 AND 1000 AND [AfternoonStartsAt] BETWEEN '10:00:00' AND '18:00:00')");
                    table.ForeignKey(
                        name: "FK_EmployeeQueuePolicies_EmployeeServices_TenantId_EmployeeServiceId",
                        columns: x => new { x.TenantId, x.EmployeeServiceId },
                        principalSchema: "ops",
                        principalTable: "EmployeeServices",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmployeeQueuePolicies_Employees_TenantId_EmployeeId",
                        columns: x => new { x.TenantId, x.EmployeeId },
                        principalSchema: "ops",
                        principalTable: "Employees",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmployeeQueuePolicies_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "dbo",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "QueueEntries",
                schema: "ops",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeQueuePolicyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeServiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    QueueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Period = table.Column<int>(type: "int", nullable: false),
                    QueueNumber = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    JoinedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CancelledAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QueueEntries", x => x.Id);
                    table.CheckConstraint("CK_QueueEntries_Cancellation", "([Status] = 5 AND [CancelledAtUtc] IS NOT NULL) OR ([Status] <> 5 AND [CancelledAtUtc] IS NULL)");
                    table.CheckConstraint("CK_QueueEntries_Number", "[QueueNumber] > 0");
                    table.CheckConstraint("CK_QueueEntries_Period", "[Period] IN (1, 2, 3)");
                    table.CheckConstraint("CK_QueueEntries_Status", "[Status] IN (1, 2, 3, 4, 5, 6)");
                    table.ForeignKey(
                        name: "FK_QueueEntries_EmployeeQueuePolicies_TenantId_EmployeeQueuePolicyId",
                        columns: x => new { x.TenantId, x.EmployeeQueuePolicyId },
                        principalSchema: "ops",
                        principalTable: "EmployeeQueuePolicies",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_QueueEntries_EmployeeServices_TenantId_EmployeeServiceId",
                        columns: x => new { x.TenantId, x.EmployeeServiceId },
                        principalSchema: "ops",
                        principalTable: "EmployeeServices",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_QueueEntries_Employees_TenantId_EmployeeId",
                        columns: x => new { x.TenantId, x.EmployeeId },
                        principalSchema: "ops",
                        principalTable: "Employees",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_QueueEntries_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "dbo",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_QueueEntries_Users_CustomerId",
                        column: x => x.CustomerId,
                        principalSchema: "dbo",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeQueuePolicies_TenantId_EmployeeId",
                schema: "ops",
                table: "EmployeeQueuePolicies",
                columns: new[] { "TenantId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeQueuePolicies_TenantId_EmployeeServiceId",
                schema: "ops",
                table: "EmployeeQueuePolicies",
                columns: new[] { "TenantId", "EmployeeServiceId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_QueueEntries_CustomerId",
                schema: "ops",
                table: "QueueEntries",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_QueueEntries_TenantId_EmployeeId",
                schema: "ops",
                table: "QueueEntries",
                columns: new[] { "TenantId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_QueueEntries_TenantId_EmployeeQueuePolicyId",
                schema: "ops",
                table: "QueueEntries",
                columns: new[] { "TenantId", "EmployeeQueuePolicyId" });

            migrationBuilder.CreateIndex(
                name: "IX_QueueEntries_TenantId_EmployeeServiceId_QueueDate_CustomerId",
                schema: "ops",
                table: "QueueEntries",
                columns: new[] { "TenantId", "EmployeeServiceId", "QueueDate", "CustomerId" },
                unique: true,
                filter: "[Status] IN (1, 2, 3) AND [IsActive] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_QueueEntries_TenantId_EmployeeServiceId_QueueDate_Period_Status",
                schema: "ops",
                table: "QueueEntries",
                columns: new[] { "TenantId", "EmployeeServiceId", "QueueDate", "Period", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_QueueEntries_TenantId_EmployeeServiceId_QueueDate_QueueNumber",
                schema: "ops",
                table: "QueueEntries",
                columns: new[] { "TenantId", "EmployeeServiceId", "QueueDate", "QueueNumber" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "QueueEntries",
                schema: "ops");

            migrationBuilder.DropTable(
                name: "EmployeeQueuePolicies",
                schema: "ops");
        }
    }
}

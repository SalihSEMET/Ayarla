using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ayarla.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddEmployeeMembershipAndServiceApprovals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Employees_TenantId_Email",
                schema: "ops",
                table: "Employees");

            migrationBuilder.DropColumn(
                name: "IsApprovedByManager",
                schema: "ops",
                table: "EmployeeServices");

            migrationBuilder.DropColumn(
                name: "Email",
                schema: "ops",
                table: "Employees");

            migrationBuilder.DropColumn(
                name: "FirstName",
                schema: "ops",
                table: "Employees");

            migrationBuilder.DropColumn(
                name: "LastName",
                schema: "ops",
                table: "Employees");

            migrationBuilder.AlterColumn<string>(
                name: "ServiceName",
                schema: "ops",
                table: "EmployeeServices",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AlterColumn<decimal>(
                name: "Price",
                schema: "ops",
                table: "EmployeeServices",
                type: "decimal(18,2)",
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,2)");

            migrationBuilder.AlterColumn<int>(
                name: "DurationInMinutes",
                schema: "ops",
                table: "EmployeeServices",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<int>(
                name: "ApprovalStatus",
                schema: "ops",
                table: "EmployeeServices",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "BufferInMinutes",
                schema: "ops",
                table: "EmployeeServices",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ProposedBufferInMinutes",
                schema: "ops",
                table: "EmployeeServices",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ProposedDurationInMinutes",
                schema: "ops",
                table: "EmployeeServices",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "RejectionReason",
                schema: "ops",
                table: "EmployeeServices",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Title",
                schema: "ops",
                table: "Employees",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AddColumn<long>(
                name: "BookingRevision",
                schema: "ops",
                table: "Employees",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<Guid>(
                name: "UserId",
                schema: "ops",
                table: "Employees",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddCheckConstraint(
                name: "CK_EmployeeServices_ApprovalState",
                schema: "ops",
                table: "EmployeeServices",
                sql: "([ApprovalStatus] = 1 AND [DurationInMinutes] IS NULL AND [BufferInMinutes] IS NULL AND [Price] IS NULL AND [RejectionReason] IS NULL) OR ([ApprovalStatus] = 2 AND [DurationInMinutes] BETWEEN 5 AND 1440 AND [BufferInMinutes] BETWEEN 0 AND 240 AND [Price] >= 0 AND [RejectionReason] IS NULL) OR ([ApprovalStatus] = 3 AND [DurationInMinutes] IS NULL AND [BufferInMinutes] IS NULL AND [Price] IS NULL AND [RejectionReason] IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EmployeeServices_ProposalTiming",
                schema: "ops",
                table: "EmployeeServices",
                sql: "[ProposedDurationInMinutes] BETWEEN 5 AND 1440 AND [ProposedBufferInMinutes] BETWEEN 0 AND 240");

            migrationBuilder.CreateIndex(
                name: "IX_Employees_TenantId_UserId",
                schema: "ops",
                table: "Employees",
                columns: new[] { "TenantId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Employees_UserId",
                schema: "ops",
                table: "Employees",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_Employees_Users_UserId",
                schema: "ops",
                table: "Employees",
                column: "UserId",
                principalSchema: "dbo",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Employees_Users_UserId",
                schema: "ops",
                table: "Employees");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EmployeeServices_ApprovalState",
                schema: "ops",
                table: "EmployeeServices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EmployeeServices_ProposalTiming",
                schema: "ops",
                table: "EmployeeServices");

            migrationBuilder.DropIndex(
                name: "IX_Employees_TenantId_UserId",
                schema: "ops",
                table: "Employees");

            migrationBuilder.DropIndex(
                name: "IX_Employees_UserId",
                schema: "ops",
                table: "Employees");

            migrationBuilder.DropColumn(
                name: "ApprovalStatus",
                schema: "ops",
                table: "EmployeeServices");

            migrationBuilder.DropColumn(
                name: "BufferInMinutes",
                schema: "ops",
                table: "EmployeeServices");

            migrationBuilder.DropColumn(
                name: "ProposedBufferInMinutes",
                schema: "ops",
                table: "EmployeeServices");

            migrationBuilder.DropColumn(
                name: "ProposedDurationInMinutes",
                schema: "ops",
                table: "EmployeeServices");

            migrationBuilder.DropColumn(
                name: "RejectionReason",
                schema: "ops",
                table: "EmployeeServices");

            migrationBuilder.DropColumn(
                name: "BookingRevision",
                schema: "ops",
                table: "Employees");

            migrationBuilder.DropColumn(
                name: "UserId",
                schema: "ops",
                table: "Employees");

            migrationBuilder.AlterColumn<string>(
                name: "ServiceName",
                schema: "ops",
                table: "EmployeeServices",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(200)",
                oldMaxLength: 200);

            migrationBuilder.AlterColumn<decimal>(
                name: "Price",
                schema: "ops",
                table: "EmployeeServices",
                type: "decimal(18,2)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,2)",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "DurationInMinutes",
                schema: "ops",
                table: "EmployeeServices",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsApprovedByManager",
                schema: "ops",
                table: "EmployeeServices",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AlterColumn<string>(
                name: "Title",
                schema: "ops",
                table: "Employees",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(150)",
                oldMaxLength: 150);

            migrationBuilder.AddColumn<string>(
                name: "Email",
                schema: "ops",
                table: "Employees",
                type: "nvarchar(320)",
                maxLength: 320,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "FirstName",
                schema: "ops",
                table: "Employees",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "LastName",
                schema: "ops",
                table: "Employees",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_Employees_TenantId_Email",
                schema: "ops",
                table: "Employees",
                columns: new[] { "TenantId", "Email" },
                unique: true);
        }
    }
}

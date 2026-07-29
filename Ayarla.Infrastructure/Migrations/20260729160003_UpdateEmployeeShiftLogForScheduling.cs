using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ayarla.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class UpdateEmployeeShiftLogForScheduling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CheckOutTime",
                schema: "dbo",
                table: "EmployeeShiftLogs");

            migrationBuilder.RenameColumn(
                name: "CheckInTime",
                schema: "dbo",
                table: "EmployeeShiftLogs",
                newName: "ShiftDate");

            migrationBuilder.AddColumn<TimeSpan>(
                name: "EndTime",
                schema: "dbo",
                table: "EmployeeShiftLogs",
                type: "time",
                nullable: false,
                defaultValue: new TimeSpan(0, 0, 0, 0, 0));

            migrationBuilder.AddColumn<string>(
                name: "Notes",
                schema: "dbo",
                table: "EmployeeShiftLogs",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<TimeSpan>(
                name: "StartTime",
                schema: "dbo",
                table: "EmployeeShiftLogs",
                type: "time",
                nullable: false,
                defaultValue: new TimeSpan(0, 0, 0, 0, 0));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EndTime",
                schema: "dbo",
                table: "EmployeeShiftLogs");

            migrationBuilder.DropColumn(
                name: "Notes",
                schema: "dbo",
                table: "EmployeeShiftLogs");

            migrationBuilder.DropColumn(
                name: "StartTime",
                schema: "dbo",
                table: "EmployeeShiftLogs");

            migrationBuilder.RenameColumn(
                name: "ShiftDate",
                schema: "dbo",
                table: "EmployeeShiftLogs",
                newName: "CheckInTime");

            migrationBuilder.AddColumn<DateTime>(
                name: "CheckOutTime",
                schema: "dbo",
                table: "EmployeeShiftLogs",
                type: "datetime2",
                nullable: true);
        }
    }
}

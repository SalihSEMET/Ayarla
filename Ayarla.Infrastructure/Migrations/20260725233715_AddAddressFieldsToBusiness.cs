using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ayarla.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddAddressFieldsToBusiness : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameTable(
                name: "EmployeeServices",
                newName: "EmployeeServices",
                newSchema: "dbo");

            migrationBuilder.RenameTable(
                name: "Appointments",
                newName: "Appointments",
                newSchema: "dbo");

            migrationBuilder.AddColumn<string>(
                name: "AddressDetail",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "City",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "District",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Neighborhood",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Street",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AddressDetail",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "City",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "District",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "Neighborhood",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "Street",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.RenameTable(
                name: "EmployeeServices",
                schema: "dbo",
                newName: "EmployeeServices");

            migrationBuilder.RenameTable(
                name: "Appointments",
                schema: "dbo",
                newName: "Appointments");
        }
    }
}

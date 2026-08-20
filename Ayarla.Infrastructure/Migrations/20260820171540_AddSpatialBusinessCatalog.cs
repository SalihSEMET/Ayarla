using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

namespace Ayarla.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSpatialBusinessCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Businesses_TenantId",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.RenameColumn(
                name: "AvarageRating",
                schema: "dbo",
                table: "Businesses",
                newName: "AverageRating");

            migrationBuilder.AlterColumn<string>(
                name: "Street",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AlterColumn<string>(
                name: "Neighborhood",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AlterColumn<string>(
                name: "Name",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AlterColumn<string>(
                name: "LogoUrl",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(2048)",
                maxLength: 2048,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "District",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AlterColumn<string>(
                name: "City",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AlterColumn<string>(
                name: "Category",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AlterColumn<string>(
                name: "AddressDetail",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.AddColumn<Point>(
                name: "Location",
                schema: "dbo",
                table: "Businesses",
                type: "geography",
                nullable: true);

            migrationBuilder.Sql(
                "UPDATE [dbo].[Businesses] " +
                "SET [Location] = geography::Point([Latitude], [Longitude], 4326);");

            migrationBuilder.AlterColumn<Point>(
                name: "Location",
                schema: "dbo",
                table: "Businesses",
                type: "geography",
                nullable: false,
                oldClrType: typeof(Point),
                oldType: "geography",
                oldNullable: true);

            migrationBuilder.DropColumn(
                name: "Latitude",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "Longitude",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.AddColumn<int>(
                name: "ReviewCount",
                schema: "dbo",
                table: "Businesses",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "BusinessOpeningHours",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    BusinessId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DayOfWeek = table.Column<int>(type: "int", nullable: false),
                    OpensAt = table.Column<TimeOnly>(type: "time", nullable: true),
                    ClosesAt = table.Column<TimeOnly>(type: "time", nullable: true),
                    IsClosed = table.Column<bool>(type: "bit", nullable: false),
                    IsOpen24Hours = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BusinessOpeningHours", x => x.Id);
                    table.CheckConstraint("CK_BusinessOpeningHours_DayOfWeek", "[DayOfWeek] BETWEEN 0 AND 6");
                    table.CheckConstraint("CK_BusinessOpeningHours_State", "([IsClosed] = 1 AND [IsOpen24Hours] = 0 AND [OpensAt] IS NULL AND [ClosesAt] IS NULL) OR ([IsClosed] = 0 AND [IsOpen24Hours] = 1 AND [OpensAt] IS NULL AND [ClosesAt] IS NULL) OR ([IsClosed] = 0 AND [IsOpen24Hours] = 0 AND [OpensAt] IS NOT NULL AND [ClosesAt] IS NOT NULL AND [OpensAt] <> [ClosesAt])");
                    table.ForeignKey(
                        name: "FK_BusinessOpeningHours_Businesses_BusinessId",
                        column: x => x.BusinessId,
                        principalSchema: "dbo",
                        principalTable: "Businesses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Businesses_City_District_Category_AverageRating",
                schema: "dbo",
                table: "Businesses",
                columns: new[] { "City", "District", "Category", "AverageRating" });

            migrationBuilder.CreateIndex(
                name: "IX_Businesses_TenantId",
                schema: "dbo",
                table: "Businesses",
                column: "TenantId",
                unique: true);

            migrationBuilder.Sql(
                "CREATE SPATIAL INDEX [IX_Businesses_Location] " +
                "ON [dbo].[Businesses]([Location]) USING GEOGRAPHY_AUTO_GRID;");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Businesses_LocationSrid",
                schema: "dbo",
                table: "Businesses",
                sql: "[Location].STSrid = 4326");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Businesses_Rating",
                schema: "dbo",
                table: "Businesses",
                sql: "[AverageRating] BETWEEN 0 AND 5 AND [ReviewCount] >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_BusinessOpeningHours_BusinessId_DayOfWeek",
                schema: "dbo",
                table: "BusinessOpeningHours",
                columns: new[] { "BusinessId", "DayOfWeek" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BusinessOpeningHours",
                schema: "dbo");

            migrationBuilder.DropIndex(
                name: "IX_Businesses_City_District_Category_AverageRating",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.DropIndex(
                name: "IX_Businesses_TenantId",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.Sql(
                "DROP INDEX [IX_Businesses_Location] ON [dbo].[Businesses];");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Businesses_LocationSrid",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Businesses_Rating",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.AddColumn<double>(
                name: "Latitude",
                schema: "dbo",
                table: "Businesses",
                type: "float",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<double>(
                name: "Longitude",
                schema: "dbo",
                table: "Businesses",
                type: "float",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.Sql(
                "UPDATE [dbo].[Businesses] " +
                "SET [Latitude] = [Location].Lat, [Longitude] = [Location].Long;");

            migrationBuilder.DropColumn(
                name: "Location",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "ReviewCount",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.RenameColumn(
                name: "AverageRating",
                schema: "dbo",
                table: "Businesses",
                newName: "AvarageRating");

            migrationBuilder.AlterColumn<string>(
                name: "Street",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(200)",
                oldMaxLength: 200);

            migrationBuilder.AlterColumn<string>(
                name: "Neighborhood",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(150)",
                oldMaxLength: 150);

            migrationBuilder.AlterColumn<string>(
                name: "Name",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(200)",
                oldMaxLength: 200);

            migrationBuilder.AlterColumn<string>(
                name: "LogoUrl",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(max)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(2048)",
                oldMaxLength: 2048,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "District",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldMaxLength: 100);

            migrationBuilder.AlterColumn<string>(
                name: "City",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldMaxLength: 100);

            migrationBuilder.AlterColumn<string>(
                name: "Category",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldMaxLength: 100);

            migrationBuilder.AlterColumn<string>(
                name: "AddressDetail",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(500)",
                oldMaxLength: 500);

            migrationBuilder.CreateIndex(
                name: "IX_Businesses_TenantId",
                schema: "dbo",
                table: "Businesses",
                column: "TenantId");
        }
    }
}

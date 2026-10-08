using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ayarla.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMarketplaceExperience : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Description",
                schema: "ops",
                table: "EmployeeServices",
                type: "nvarchar(1500)",
                maxLength: 1500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Biography",
                schema: "ops",
                table: "Employees",
                type: "nvarchar(1500)",
                maxLength: 1500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Amenities",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "CategoryId",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "other");

            migrationBuilder.AddColumn<string>(
                name: "Description",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(3000)",
                maxLength: 3000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "InstagramUrl",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Phone",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WebsiteUrl",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            // Preserve the original free-text label; only recognized legacy values are categorized.
            migrationBuilder.Sql("""
                UPDATE [dbo].[Businesses] SET [CategoryId] = CASE
                  WHEN LOWER(LTRIM(RTRIM([Category]))) COLLATE Turkish_100_CI_AI IN (N'hair',N'Kuaför') THEN N'hair'
                  WHEN LOWER(LTRIM(RTRIM([Category]))) COLLATE Turkish_100_CI_AI IN (N'barber',N'Berber') THEN N'barber'
                  WHEN LOWER(LTRIM(RTRIM([Category]))) COLLATE Turkish_100_CI_AI IN (N'beauty',N'Güzellik',N'Güzellik salonu',N'Güzellik ve bakım',N'Bakım') THEN N'beauty'
                  WHEN LOWER(LTRIM(RTRIM([Category]))) COLLATE Turkish_100_CI_AI IN (N'spa',N'Masaj',N'Spa ve masaj') THEN N'spa'
                  WHEN LOWER(LTRIM(RTRIM([Category]))) COLLATE Turkish_100_CI_AI IN (N'fitness',N'Spor ve fitness') THEN N'fitness'
                  WHEN LOWER(LTRIM(RTRIM([Category]))) COLLATE Turkish_100_CI_AI IN (N'pet',N'Evcil hayvan bakımı') THEN N'pet'
                  WHEN LOWER(LTRIM(RTRIM([Category]))) COLLATE Turkish_100_CI_AI IN (N'education',N'Eğitim ve danışmanlık') THEN N'education'
                  ELSE N'other' END;
                """);

            migrationBuilder.CreateTable(
                name: "CustomerBusinessBookmarks",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BusinessId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IsFavorite = table.Column<bool>(type: "bit", nullable: false),
                    ViewedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerBusinessBookmarks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CustomerBusinessBookmarks_Businesses_BusinessId",
                        column: x => x.BusinessId,
                        principalSchema: "dbo",
                        principalTable: "Businesses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerBusinessBookmarks_Users_UserId",
                        column: x => x.UserId,
                        principalSchema: "dbo",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CustomerSavedSearches",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    FiltersJson = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerSavedSearches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CustomerSavedSearches_Users_UserId",
                        column: x => x.UserId,
                        principalSchema: "dbo",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MarketplaceMedia",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BusinessId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Content = table.Column<byte[]>(type: "varbinary(max)", maxLength: 2097152, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MarketplaceMedia", x => x.Id);
                    table.CheckConstraint("CK_MarketplaceMedia_Kind", "([Kind] IN ('logo','cover','gallery') AND [EmployeeId] IS NULL) OR ([Kind] = 'employee' AND [EmployeeId] IS NOT NULL)");
                    table.CheckConstraint("CK_MarketplaceMedia_Size", "DATALENGTH([Content]) BETWEEN 1 AND 2097152");
                    table.ForeignKey(
                        name: "FK_MarketplaceMedia_Businesses_BusinessId",
                        column: x => x.BusinessId,
                        principalSchema: "dbo",
                        principalTable: "Businesses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MarketplaceMedia_Employees_TenantId_EmployeeId",
                        columns: x => new { x.TenantId, x.EmployeeId },
                        principalSchema: "ops",
                        principalTable: "Employees",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SlotWaitlistEntries",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    CustomerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BusinessId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ServiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    NotifiedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SlotWaitlistEntries", x => x.Id);
                    table.CheckConstraint("CK_SlotWaitlist_Status", "[Status] BETWEEN 1 AND 4");
                    table.ForeignKey(
                        name: "FK_SlotWaitlistEntries_Businesses_BusinessId",
                        column: x => x.BusinessId,
                        principalSchema: "dbo",
                        principalTable: "Businesses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SlotWaitlistEntries_EmployeeServices_TenantId_ServiceId",
                        columns: x => new { x.TenantId, x.ServiceId },
                        principalSchema: "ops",
                        principalTable: "EmployeeServices",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SlotWaitlistEntries_Employees_TenantId_EmployeeId",
                        columns: x => new { x.TenantId, x.EmployeeId },
                        principalSchema: "ops",
                        principalTable: "Employees",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SlotWaitlistEntries_Users_CustomerId",
                        column: x => x.CustomerId,
                        principalSchema: "dbo",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Businesses_CategoryId_City_District_AverageRating",
                schema: "dbo",
                table: "Businesses",
                columns: new[] { "CategoryId", "City", "District", "AverageRating" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Business_CategoryId",
                schema: "dbo",
                table: "Businesses",
                sql: "[CategoryId] IN ('hair','barber','beauty','spa','fitness','pet','education','other')");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerBusinessBookmarks_BusinessId",
                schema: "dbo",
                table: "CustomerBusinessBookmarks",
                column: "BusinessId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerBusinessBookmarks_UserId_BusinessId",
                schema: "dbo",
                table: "CustomerBusinessBookmarks",
                columns: new[] { "UserId", "BusinessId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CustomerSavedSearches_UserId_Name",
                schema: "dbo",
                table: "CustomerSavedSearches",
                columns: new[] { "UserId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MarketplaceMedia_BusinessId",
                schema: "dbo",
                table: "MarketplaceMedia",
                column: "BusinessId");

            migrationBuilder.CreateIndex(
                name: "IX_MarketplaceMedia_TenantId_EmployeeId",
                schema: "dbo",
                table: "MarketplaceMedia",
                columns: new[] { "TenantId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_MarketplaceMedia_TenantId_Kind_EmployeeId",
                schema: "dbo",
                table: "MarketplaceMedia",
                columns: new[] { "TenantId", "Kind", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_SlotWaitlistEntries_BusinessId",
                schema: "dbo",
                table: "SlotWaitlistEntries",
                column: "BusinessId");

            migrationBuilder.CreateIndex(
                name: "IX_SlotWaitlistEntries_CustomerId_ServiceId_Date",
                schema: "dbo",
                table: "SlotWaitlistEntries",
                columns: new[] { "CustomerId", "ServiceId", "Date" },
                unique: true,
                filter: "[Status] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_SlotWaitlistEntries_Status_ExpiresAtUtc",
                schema: "dbo",
                table: "SlotWaitlistEntries",
                columns: new[] { "Status", "ExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SlotWaitlistEntries_TenantId_EmployeeId",
                schema: "dbo",
                table: "SlotWaitlistEntries",
                columns: new[] { "TenantId", "EmployeeId" });

            migrationBuilder.CreateIndex(
                name: "IX_SlotWaitlistEntries_TenantId_ServiceId",
                schema: "dbo",
                table: "SlotWaitlistEntries",
                columns: new[] { "TenantId", "ServiceId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [dbo].[MarketplaceMedia]) OR
                   EXISTS (SELECT 1 FROM [dbo].[CustomerBusinessBookmarks]) OR
                   EXISTS (SELECT 1 FROM [dbo].[CustomerSavedSearches]) OR
                   EXISTS (SELECT 1 FROM [dbo].[SlotWaitlistEntries]) OR
                   EXISTS (SELECT 1 FROM [dbo].[Businesses] WHERE [Description] <> N'' OR [Amenities] <> N'' OR [Phone] IS NOT NULL OR [WebsiteUrl] IS NOT NULL OR [InstagramUrl] IS NOT NULL) OR
                   EXISTS (SELECT 1 FROM [ops].[Employees] WHERE [Biography] <> N'') OR
                   EXISTS (SELECT 1 FROM [ops].[EmployeeServices] WHERE [Description] <> N'')
                    THROW 51000, 'Marketplace data exists. Use reviewed roll-forward or a verified backup instead of destructive rollback.', 1;
                """);
            migrationBuilder.DropTable(
                name: "CustomerBusinessBookmarks",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "CustomerSavedSearches",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "MarketplaceMedia",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "SlotWaitlistEntries",
                schema: "dbo");

            migrationBuilder.DropIndex(
                name: "IX_Businesses_CategoryId_City_District_AverageRating",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Business_CategoryId",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "Description",
                schema: "ops",
                table: "EmployeeServices");

            migrationBuilder.DropColumn(
                name: "Biography",
                schema: "ops",
                table: "Employees");

            migrationBuilder.DropColumn(
                name: "Amenities",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "CategoryId",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "Description",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "InstagramUrl",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "Phone",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "WebsiteUrl",
                schema: "dbo",
                table: "Businesses");
        }
    }
}

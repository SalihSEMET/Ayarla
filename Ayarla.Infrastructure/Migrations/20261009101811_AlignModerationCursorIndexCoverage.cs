using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ayarla.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AlignModerationCursorIndexCoverage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ModerationReports_CreatedAt_Id",
                schema: "dbo",
                table: "ModerationReports");

            migrationBuilder.DropIndex(
                name: "IX_ModerationReports_ReporterId_CreatedAt_Id",
                schema: "dbo",
                table: "ModerationReports");

            migrationBuilder.DropIndex(
                name: "IX_ModerationReports_TargetKind_TargetId_CreatedAt_Id",
                schema: "dbo",
                table: "ModerationReports");

            migrationBuilder.CreateIndex(
                name: "IX_ModerationReports_CreatedAt_Id",
                schema: "dbo",
                table: "ModerationReports",
                columns: new[] { "CreatedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_ModerationReports_ReporterId_CreatedAt_Id",
                schema: "dbo",
                table: "ModerationReports",
                columns: new[] { "ReporterId", "CreatedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_ModerationReports_TargetKind_TargetId_CreatedAt_Id",
                schema: "dbo",
                table: "ModerationReports",
                columns: new[] { "TargetKind", "TargetId", "CreatedAt", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ModerationReports_CreatedAt_Id",
                schema: "dbo",
                table: "ModerationReports");

            migrationBuilder.DropIndex(
                name: "IX_ModerationReports_ReporterId_CreatedAt_Id",
                schema: "dbo",
                table: "ModerationReports");

            migrationBuilder.DropIndex(
                name: "IX_ModerationReports_TargetKind_TargetId_CreatedAt_Id",
                schema: "dbo",
                table: "ModerationReports");

            migrationBuilder.CreateIndex(
                name: "IX_ModerationReports_CreatedAt_Id",
                schema: "dbo",
                table: "ModerationReports",
                columns: new[] { "CreatedAt", "Id" },
                filter: "[IsActive] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_ModerationReports_ReporterId_CreatedAt_Id",
                schema: "dbo",
                table: "ModerationReports",
                columns: new[] { "ReporterId", "CreatedAt", "Id" },
                filter: "[IsActive] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_ModerationReports_TargetKind_TargetId_CreatedAt_Id",
                schema: "dbo",
                table: "ModerationReports",
                columns: new[] { "TargetKind", "TargetId", "CreatedAt", "Id" },
                filter: "[IsActive] = 1");
        }
    }
}

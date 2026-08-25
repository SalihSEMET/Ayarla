using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ayarla.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddQueueServiceLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CalledAtUtc",
                schema: "ops",
                table: "QueueEntries",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CompletedAtUtc",
                schema: "ops",
                table: "QueueEntries",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ServiceStartedAtUtc",
                schema: "ops",
                table: "QueueEntries",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_QueueEntries_Lifecycle",
                schema: "ops",
                table: "QueueEntries",
                sql: "([Status] = 1 AND [CalledAtUtc] IS NULL AND [ServiceStartedAtUtc] IS NULL AND [CompletedAtUtc] IS NULL) OR ([Status] = 2 AND [CalledAtUtc] IS NOT NULL AND [ServiceStartedAtUtc] IS NULL AND [CompletedAtUtc] IS NULL) OR ([Status] = 3 AND [CalledAtUtc] IS NOT NULL AND [ServiceStartedAtUtc] IS NOT NULL AND [CompletedAtUtc] IS NULL) OR ([Status] = 4 AND [CalledAtUtc] IS NOT NULL AND [ServiceStartedAtUtc] IS NOT NULL AND [CompletedAtUtc] IS NOT NULL) OR ([Status] IN (5, 6) AND [ServiceStartedAtUtc] IS NULL AND [CompletedAtUtc] IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_QueueEntries_Lifecycle",
                schema: "ops",
                table: "QueueEntries");

            migrationBuilder.DropColumn(
                name: "CalledAtUtc",
                schema: "ops",
                table: "QueueEntries");

            migrationBuilder.DropColumn(
                name: "CompletedAtUtc",
                schema: "ops",
                table: "QueueEntries");

            migrationBuilder.DropColumn(
                name: "ServiceStartedAtUtc",
                schema: "ops",
                table: "QueueEntries");
        }
    }
}

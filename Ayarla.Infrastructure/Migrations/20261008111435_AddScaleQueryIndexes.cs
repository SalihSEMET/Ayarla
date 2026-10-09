using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ayarla.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddScaleQueryIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Inline TVF: count/order/page stay composable in SQL. Never loads
            // candidate businesses or all opening-hour rows into the API process.
            var openHoursFunction = """
                CREATE FUNCTION [ops].[DiscoveryOpenAt]
                (@businessId uniqueidentifier, @atUtc datetime2(7), @localDate date, @windowsTimeZone nvarchar(100))
                RETURNS TABLE
                AS RETURN
                WITH Days AS (
                    SELECT CONVERT(datetime2(7), @localDate) AS DayStart,
                        ((DATEDIFF(day, CONVERT(date, '19000107', 112), @localDate) % 7) + 7) % 7 AS Today
                ), RawWindows AS (
                    SELECT
                        CASE WHEN h.DayOfWeek = d.Today AND h.IsOpen24Hours = 0
                            THEN DATEADD(day, DATEDIFF(day, CONVERT(date, '19000101', 112), @localDate), CONVERT(datetime2(7), h.OpensAt))
                            ELSE d.DayStart END AS StartLocal,
                        CASE WHEN h.DayOfWeek <> d.Today
                            THEN DATEADD(day, DATEDIFF(day, CONVERT(date, '19000101', 112), @localDate), CONVERT(datetime2(7), h.ClosesAt))
                            WHEN h.IsOpen24Hours = 1 OR h.OpensAt > h.ClosesAt THEN DATEADD(day, 1, d.DayStart)
                            ELSE DATEADD(day, DATEDIFF(day, CONVERT(date, '19000101', 112), @localDate), CONVERT(datetime2(7), h.ClosesAt))
                        END AS EndLocal
                    FROM dbo.BusinessOpeningHours h CROSS JOIN Days d
                    WHERE h.BusinessId = @businessId AND h.IsActive = 1 AND h.IsClosed = 0 AND
                        (h.DayOfWeek = d.Today OR (h.DayOfWeek = (d.Today + 6) % 7 AND
                            h.IsOpen24Hours = 0 AND h.OpensAt > h.ClosesAt))
                ), Windows AS (
                    SELECT StartLocal, EndLocal FROM RawWindows WHERE StartLocal < EndLocal
                ), Merged AS (
                    -- There are at most two windows (today and yesterday's overnight).
                    SELECT MIN(StartLocal) AS StartLocal, MAX(EndLocal) AS EndLocal FROM Windows
                    HAVING COUNT(*) > 0 AND MIN(EndLocal) >= MAX(StartLocal)
                    UNION ALL
                    SELECT StartLocal, EndLocal FROM Windows
                    WHERE (SELECT MIN(EndLocal) FROM Windows) < (SELECT MAX(StartLocal) FROM Windows)
                ), Zoned AS (
                    SELECT StartLocal, EndLocal, StartLocal AT TIME ZONE @windowsTimeZone AS StartZoned,
                        EndLocal AT TIME ZONE @windowsTimeZone AS EndZoned FROM Merged
                )
                SELECT CAST(1 AS bit) AS IsOpen FROM Zoned
                -- A skipped DST boundary fails closed, never silently shifts the hours.
                WHERE CONVERT(datetime2(7), StartZoned) = StartLocal AND CONVERT(datetime2(7), EndZoned) = EndLocal
                    AND NOT EXISTS (SELECT 1 FROM Zoned z WHERE
                        CONVERT(datetime2(7), z.StartZoned) <> z.StartLocal OR CONVERT(datetime2(7), z.EndZoned) <> z.EndLocal)
                    AND CONVERT(datetime2(7), SWITCHOFFSET(StartZoned, '+00:00')) <= @atUtc
                    AND CONVERT(datetime2(7), SWITCHOFFSET(EndZoned, '+00:00')) > @atUtc;
                """;
            // CREATE FUNCTION must be the first statement in its batch. Nest it
            // so generated (including transactional/idempotent) scripts are valid.
            migrationBuilder.Sql("EXEC(N'" + openHoursFunction.Replace("'", "''") + "');");
            migrationBuilder.DropIndex(
                name: "IX_Conversations_CustomerId",
                schema: "ops",
                table: "Conversations");

            migrationBuilder.AddColumn<string>(
                name: "SearchCity",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true,
                computedColumnSql: "[City]",
                stored: true,
                collation: "Turkish_100_CI_AI");

            migrationBuilder.AddColumn<string>(
                name: "SearchDistrict",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true,
                computedColumnSql: "[District]",
                stored: true,
                collation: "Turkish_100_CI_AI");

            migrationBuilder.CreateIndex(
                name: "IX_Reviews_TenantId_CreatedAt_Id",
                schema: "ops",
                table: "Reviews",
                columns: new[] { "TenantId", "CreatedAt", "Id" },
                filter: "[IsActive] = 1 AND [IsModerationHidden] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Conversations_CustomerId_LastMessageAtUtc_Id",
                schema: "ops",
                table: "Conversations",
                columns: new[] { "CustomerId", "LastMessageAtUtc", "Id" },
                filter: "[IsActive] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_Conversations_TenantId_LastMessageAtUtc_Id",
                schema: "ops",
                table: "Conversations",
                columns: new[] { "TenantId", "LastMessageAtUtc", "Id" },
                filter: "[IsActive] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_ChatMessages_TenantId_ConversationId_SentAtUtc_Id",
                schema: "ops",
                table: "ChatMessages",
                columns: new[] { "TenantId", "ConversationId", "SentAtUtc", "Id" },
                filter: "[IsActive] = 1 AND [IsModerationHidden] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Businesses_CreatedAt_Id",
                schema: "dbo",
                table: "Businesses",
                columns: new[] { "CreatedAt", "Id" },
                filter: "[IsActive] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_Businesses_SearchCity_SearchDistrict_CategoryId_AverageRating_Id",
                schema: "dbo",
                table: "Businesses",
                columns: new[] { "SearchCity", "SearchDistrict", "CategoryId", "AverageRating", "Id" },
                filter: "[IsActive] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_Businesses_TimeZoneId_Id",
                schema: "dbo",
                table: "Businesses",
                columns: new[] { "TimeZoneId", "Id" },
                filter: "[IsActive] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_AvailabilityExceptions_BusinessClosures",
                schema: "ops",
                table: "AvailabilityExceptions",
                columns: new[] { "TenantId", "StartsAtUtc", "EndsAtUtc" },
                filter: "[IsActive] = 1 AND [Kind] = 3");

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_TenantId_StartAtUtc_Id",
                schema: "ops",
                table: "Appointments",
                columns: new[] { "TenantId", "StartAtUtc", "Id" },
                filter: "[IsActive] = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS [ops].[DiscoveryOpenAt];");
            migrationBuilder.DropIndex(
                name: "IX_Reviews_TenantId_CreatedAt_Id",
                schema: "ops",
                table: "Reviews");

            migrationBuilder.DropIndex(
                name: "IX_Conversations_CustomerId_LastMessageAtUtc_Id",
                schema: "ops",
                table: "Conversations");

            migrationBuilder.DropIndex(
                name: "IX_Conversations_TenantId_LastMessageAtUtc_Id",
                schema: "ops",
                table: "Conversations");

            migrationBuilder.DropIndex(
                name: "IX_ChatMessages_TenantId_ConversationId_SentAtUtc_Id",
                schema: "ops",
                table: "ChatMessages");

            migrationBuilder.DropIndex(
                name: "IX_Businesses_CreatedAt_Id",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.DropIndex(
                name: "IX_Businesses_SearchCity_SearchDistrict_CategoryId_AverageRating_Id",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.DropIndex(
                name: "IX_Businesses_TimeZoneId_Id",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.DropIndex(
                name: "IX_AvailabilityExceptions_BusinessClosures",
                schema: "ops",
                table: "AvailabilityExceptions");

            migrationBuilder.DropIndex(
                name: "IX_Appointments_TenantId_StartAtUtc_Id",
                schema: "ops",
                table: "Appointments");

            migrationBuilder.DropColumn(
                name: "SearchCity",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "SearchDistrict",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.CreateIndex(
                name: "IX_Conversations_CustomerId",
                schema: "ops",
                table: "Conversations",
                column: "CustomerId");
        }
    }
}

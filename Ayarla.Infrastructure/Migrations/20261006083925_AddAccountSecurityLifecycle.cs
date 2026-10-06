using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ayarla.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddAccountSecurityLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "EmailVerifiedAtUtc",
                schema: "dbo",
                table: "Users",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "FailedLoginCount",
                schema: "dbo",
                table: "Users",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long>(
                name: "LastMfaTimeWindow",
                schema: "dbo",
                table: "Users",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<DateTime>(
                name: "LockedUntilUtc",
                schema: "dbo",
                table: "Users",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PendingMfaExpiresAtUtc",
                schema: "dbo",
                table: "Users",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProtectedMfaSecret",
                schema: "dbo",
                table: "Users",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProtectedPendingMfaSecret",
                schema: "dbo",
                table: "Users",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "SecurityRevision",
                schema: "dbo",
                table: "Users",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<byte[]>(
                name: "SecurityRowVersion",
                schema: "dbo",
                table: "Users",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<bool>(
                name: "MfaVerified",
                schema: "dbo",
                table: "AuthSessions",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<long>(
                name: "SecurityRevision",
                schema: "dbo",
                table: "AuthSessions",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateTable(
                name: "AccountEmailDeliveryAttempts",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountEmailDeliveryAttempts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AccountEmailDeliveryStates",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    PausedUntilUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastErrorCode = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountEmailDeliveryStates", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AccountEmailOutbox",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    ProtectedPayload = table.Column<string>(type: "nvarchar(max)", maxLength: 16000, nullable: false),
                    Template = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    AttemptCount = table.Column<int>(type: "int", nullable: false),
                    NextAttemptAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LeaseExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeliveredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    PermanentlyFailed = table.Column<bool>(type: "bit", nullable: false),
                    LastErrorCode = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountEmailOutbox", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AccountSecurityTokens",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Purpose = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    TokenHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    SecurityRevision = table.Column<long>(type: "bigint", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ConsumedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountSecurityTokens", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RevokedSessionFamilies",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FamilyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RevokedSessionFamilies", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TrustAuditEvents",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TargetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrustAuditEvents", x => x.Id);
                });

            migrationBuilder.InsertData(
                schema: "dbo",
                table: "AccountEmailDeliveryStates",
                columns: new[] { "Id", "CreatedAt", "IsActive", "LastErrorCode", "PausedUntilUtc", "UpdatedAt" },
                values: new object[] { new Guid("98958a49-327a-4851-94cb-1a9b45ca0f3e"), new DateTime(2026, 10, 6, 0, 0, 0, 0, DateTimeKind.Utc), true, null, null, null });

            migrationBuilder.CreateIndex(
                name: "IX_AccountEmailDeliveryAttempts_CreatedAt",
                schema: "dbo",
                table: "AccountEmailDeliveryAttempts",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_AccountEmailOutbox_DeliveredAtUtc_PermanentlyFailed_NextAttemptAtUtc",
                schema: "dbo",
                table: "AccountEmailOutbox",
                columns: new[] { "DeliveredAtUtc", "PermanentlyFailed", "NextAttemptAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AccountSecurityTokens_TokenHash",
                schema: "dbo",
                table: "AccountSecurityTokens",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AccountSecurityTokens_UserId_Purpose_CreatedAt",
                schema: "dbo",
                table: "AccountSecurityTokens",
                columns: new[] { "UserId", "Purpose", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_RevokedSessionFamilies_FamilyId",
                schema: "dbo",
                table: "RevokedSessionFamilies",
                column: "FamilyId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TrustAuditEvents_TargetId_CreatedAt",
                schema: "dbo",
                table: "TrustAuditEvents",
                columns: new[] { "TargetId", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AccountEmailDeliveryAttempts",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "AccountEmailDeliveryStates",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "AccountEmailOutbox",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "AccountSecurityTokens",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "RevokedSessionFamilies",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "TrustAuditEvents",
                schema: "dbo");

            migrationBuilder.DropColumn(
                name: "EmailVerifiedAtUtc",
                schema: "dbo",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "FailedLoginCount",
                schema: "dbo",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "LastMfaTimeWindow",
                schema: "dbo",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "LockedUntilUtc",
                schema: "dbo",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "PendingMfaExpiresAtUtc",
                schema: "dbo",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "ProtectedMfaSecret",
                schema: "dbo",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "ProtectedPendingMfaSecret",
                schema: "dbo",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "SecurityRevision",
                schema: "dbo",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "SecurityRowVersion",
                schema: "dbo",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "MfaVerified",
                schema: "dbo",
                table: "AuthSessions");

            migrationBuilder.DropColumn(
                name: "SecurityRevision",
                schema: "dbo",
                table: "AuthSessions");
        }
    }
}

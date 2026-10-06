using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ayarla.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddBusinessTrustAndModeration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsTrustSuspended",
                schema: "dbo",
                table: "Users",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsModerationHidden",
                schema: "ops",
                table: "Reviews",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsModerationHidden",
                schema: "ops",
                table: "ChatMessages",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<byte[]>(
                name: "TrustRowVersion",
                schema: "dbo",
                table: "Businesses",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<string>(
                name: "VerificationAppeal",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "VerificationChangedAtUtc",
                schema: "dbo",
                table: "Businesses",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VerificationEvidence",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VerificationReason",
                schema: "dbo",
                table: "Businesses",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "VerificationStatus",
                schema: "dbo",
                table: "Businesses",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<Guid>(
                name: "VerifiedBy",
                schema: "dbo",
                table: "Businesses",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ConsumedLocationProofs",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BusinessId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TokenHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Nonce = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConsumedLocationProofs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ConsumedLocationProofs_Businesses_BusinessId",
                        column: x => x.BusinessId,
                        principalSchema: "dbo",
                        principalTable: "Businesses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ConsumedLocationProofs_Users_OwnerId",
                        column: x => x.OwnerId,
                        principalSchema: "dbo",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EmployeeInvitations",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InviterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecipientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    TokenHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ConsumedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeInvitations", x => x.Id);
                    table.CheckConstraint("CK_EmployeeInvitations_Lifetime", "[ExpiresAtUtc] > [CreatedAt]");
                    table.CheckConstraint("CK_EmployeeInvitations_State", "([Status] = 'Pending' AND [ConsumedAtUtc] IS NULL) OR ([Status] IN ('Accepted','Rejected','Cancelled','Expired') AND [ConsumedAtUtc] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_EmployeeInvitations_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "dbo",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmployeeInvitations_Users_InviterId",
                        column: x => x.InviterId,
                        principalSchema: "dbo",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmployeeInvitations_Users_RecipientId",
                        column: x => x.RecipientId,
                        principalSchema: "dbo",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ModerationReports",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    ReporterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TargetKind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    TargetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Decision = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    DecisionReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    DecidedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DecidedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AppealReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    AppellantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AppealDecisionReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    AppealDecision = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    EnforcementActive = table.Column<bool>(type: "bit", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ModerationReports", x => x.Id);
                    table.CheckConstraint("CK_ModerationReports_Status", "[Status] IN ('Open','Resolved','Appealed','Closed')");
                    table.CheckConstraint("CK_ModerationReports_Target", "[TargetKind] IN ('User','Review','ChatMessage')");
                    table.ForeignKey(
                        name: "FK_ModerationReports_Users_ReporterId",
                        column: x => x.ReporterId,
                        principalSchema: "dbo",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "UserBlocks",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    BlockerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BlockedId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserBlocks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserBlocks_Users_BlockedId",
                        column: x => x.BlockedId,
                        principalSchema: "dbo",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_UserBlocks_Users_BlockerId",
                        column: x => x.BlockerId,
                        principalSchema: "dbo",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Businesses_VerificationStatus_CreatedAt",
                schema: "dbo",
                table: "Businesses",
                columns: new[] { "VerificationStatus", "CreatedAt" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Businesses_VerificationStatus",
                schema: "dbo",
                table: "Businesses",
                sql: "[VerificationStatus] IN (1,2,3,4)");

            migrationBuilder.CreateIndex(
                name: "IX_ConsumedLocationProofs_ApplicationId",
                schema: "dbo",
                table: "ConsumedLocationProofs",
                column: "ApplicationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ConsumedLocationProofs_BusinessId",
                schema: "dbo",
                table: "ConsumedLocationProofs",
                column: "BusinessId");

            migrationBuilder.CreateIndex(
                name: "IX_ConsumedLocationProofs_Nonce",
                schema: "dbo",
                table: "ConsumedLocationProofs",
                column: "Nonce",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ConsumedLocationProofs_OwnerId",
                schema: "dbo",
                table: "ConsumedLocationProofs",
                column: "OwnerId");

            migrationBuilder.CreateIndex(
                name: "IX_ConsumedLocationProofs_TokenHash",
                schema: "dbo",
                table: "ConsumedLocationProofs",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeInvitations_InviterId",
                schema: "dbo",
                table: "EmployeeInvitations",
                column: "InviterId");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeInvitations_RecipientId",
                schema: "dbo",
                table: "EmployeeInvitations",
                column: "RecipientId");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeInvitations_TenantId_RecipientId",
                schema: "dbo",
                table: "EmployeeInvitations",
                columns: new[] { "TenantId", "RecipientId" },
                unique: true,
                filter: "[Status] = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeInvitations_TokenHash",
                schema: "dbo",
                table: "EmployeeInvitations",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ModerationReports_ReporterId_TargetKind_TargetId",
                schema: "dbo",
                table: "ModerationReports",
                columns: new[] { "ReporterId", "TargetKind", "TargetId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ModerationReports_Status_CreatedAt",
                schema: "dbo",
                table: "ModerationReports",
                columns: new[] { "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_UserBlocks_BlockedId",
                schema: "dbo",
                table: "UserBlocks",
                column: "BlockedId");

            migrationBuilder.CreateIndex(
                name: "IX_UserBlocks_BlockerId_BlockedId",
                schema: "dbo",
                table: "UserBlocks",
                columns: new[] { "BlockerId", "BlockedId" },
                unique: true);

            // Preserve legacy operations, but do not treat GPS as business-identity proof.
            migrationBuilder.Sql("""
                UPDATE [dbo].[Businesses]
                SET [VerificationReason] = N'Legacy registration requires independent business trust review.',
                    [VerificationChangedAtUtc] = SYSUTCDATETIME();
                INSERT INTO [dbo].[TrustAuditEvents]
                    ([Id], [ActorUserId], [TenantId], [TargetId], [Action], [Reason], [CreatedAt], [IsActive])
                SELECT NEWID(), '00000000-0000-0000-0000-000000000000', [TenantId], [Id],
                    N'business.legacy-review-required', N'System migration: GPS registration is not identity proof; pending manual review.',
                    SYSUTCDATETIME(), 1
                FROM [dbo].[Businesses];
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConsumedLocationProofs",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "EmployeeInvitations",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "ModerationReports",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "UserBlocks",
                schema: "dbo");

            migrationBuilder.DropIndex(
                name: "IX_Businesses_VerificationStatus_CreatedAt",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Businesses_VerificationStatus",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "IsTrustSuspended",
                schema: "dbo",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "IsModerationHidden",
                schema: "ops",
                table: "Reviews");

            migrationBuilder.DropColumn(
                name: "IsModerationHidden",
                schema: "ops",
                table: "ChatMessages");

            migrationBuilder.DropColumn(
                name: "TrustRowVersion",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "VerificationAppeal",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "VerificationChangedAtUtc",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "VerificationEvidence",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "VerificationReason",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "VerificationStatus",
                schema: "dbo",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "VerifiedBy",
                schema: "dbo",
                table: "Businesses");
        }
    }
}

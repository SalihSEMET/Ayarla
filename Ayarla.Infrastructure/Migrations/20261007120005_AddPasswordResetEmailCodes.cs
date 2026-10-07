using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ayarla.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPasswordResetEmailCodes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "FailedAttemptCount",
                schema: "dbo",
                table: "AccountSecurityTokens",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ProtectedChallengeKey",
                schema: "dbo",
                table: "AccountSecurityTokens",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FailedAttemptCount",
                schema: "dbo",
                table: "AccountSecurityTokens");

            migrationBuilder.DropColumn(
                name: "ProtectedChallengeKey",
                schema: "dbo",
                table: "AccountSecurityTokens");
        }
    }
}

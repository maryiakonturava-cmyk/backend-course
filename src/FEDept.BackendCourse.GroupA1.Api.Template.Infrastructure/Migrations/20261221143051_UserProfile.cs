using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FEDept.BackendCourse.GroupA1.Api.Template.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class UserProfile : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DisplayName",
                table: "Users",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PhotoKey",
                table: "Users",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_PhotoKey",
                table: "Users",
                column: "PhotoKey",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Users_DisplayName",
                table: "Users",
                sql: "\"DisplayName\" IS NULL OR (char_length(\"DisplayName\") BETWEEN 1 AND 80 AND \"DisplayName\" !~ '[\\x01-\\x1f\\x7f-\\x9f]')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Users_Status",
                table: "Users",
                sql: "\"Status\" IN ('Pending', 'Active', 'Blocked', 'Deleting', 'Deleted')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Users_PhotoKey",
                table: "Users");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Users_DisplayName",
                table: "Users");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Users_Status",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "DisplayName",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "PhotoKey",
                table: "Users");
        }
    }
}

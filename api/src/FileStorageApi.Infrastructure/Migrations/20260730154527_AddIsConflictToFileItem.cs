using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FileStorageApi.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddIsConflictToFileItem : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_conflict",
                table: "files",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "is_conflict",
                table: "files");
        }
    }
}

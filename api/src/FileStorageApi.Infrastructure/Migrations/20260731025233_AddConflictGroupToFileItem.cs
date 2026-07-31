using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FileStorageApi.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddConflictGroupToFileItem : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "conflict_group_id",
                table: "files",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "conflict_type",
                table: "files",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "original_file_name",
                table: "files",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_files_conflict_group_id",
                table: "files",
                column: "conflict_group_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_files_conflict_group_id",
                table: "files");

            migrationBuilder.DropColumn(
                name: "conflict_group_id",
                table: "files");

            migrationBuilder.DropColumn(
                name: "conflict_type",
                table: "files");

            migrationBuilder.DropColumn(
                name: "original_file_name",
                table: "files");
        }
    }
}

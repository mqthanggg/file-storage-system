using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FileStorageApi.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddBlockDeduplication : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "blocks",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    blob_block_id = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_blocks", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "file_blocks",
                columns: table => new
                {
                    file_id = table.Column<Guid>(type: "uuid", nullable: false),
                    block_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence_number = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_file_blocks", x => new { x.file_id, x.block_id, x.sequence_number });
                    table.ForeignKey(
                        name: "fk_file_blocks_blocks_block_id",
                        column: x => x.block_id,
                        principalTable: "blocks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_file_blocks_files_file_id",
                        column: x => x.file_id,
                        principalTable: "files",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_files_container_id_path_display_name",
                table: "files",
                columns: new[] { "container_id", "path", "display_name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_blocks_hash",
                table: "blocks",
                column: "hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_file_blocks_block_id",
                table: "file_blocks",
                column: "block_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "file_blocks");

            migrationBuilder.DropTable(
                name: "blocks");

            migrationBuilder.DropIndex(
                name: "ix_files_container_id_path_display_name",
                table: "files");
        }
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FileStorageApi.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ClearStaleBlockMetadata : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM file_blocks; DELETE FROM blocks;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}

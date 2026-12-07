using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IdeaDiscovery.Api.Migrations
{
    /// <inheritdoc />
    public partial class AiModes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Mode",
                table: "LeadDrafts",
                type: "TEXT",
                nullable: false,
                defaultValue: "Review");

            migrationBuilder.AddColumn<string>(
                name: "AiMode",
                table: "Conversations",
                type: "TEXT",
                nullable: false,
                defaultValue: "Review");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Mode",
                table: "LeadDrafts");

            migrationBuilder.DropColumn(
                name: "AiMode",
                table: "Conversations");
        }
    }
}

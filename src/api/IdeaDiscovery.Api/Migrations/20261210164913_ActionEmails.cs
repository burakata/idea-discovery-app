using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IdeaDiscovery.Api.Migrations
{
    /// <inheritdoc />
    public partial class ActionEmails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "EmailNotifications",
                table: "Users",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastOpenedAt",
                table: "ProjectMembers",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "NotifiedAt",
                table: "ProjectMembers",
                type: "TEXT",
                nullable: true);

            // Members already in a project count as having just opened it, so nobody is emailed about
            // what was waiting before this change.
            migrationBuilder.Sql("UPDATE ProjectMembers SET LastOpenedAt = strftime('%Y-%m-%d %H:%M:%f', 'now');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EmailNotifications",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "LastOpenedAt",
                table: "ProjectMembers");

            migrationBuilder.DropColumn(
                name: "NotifiedAt",
                table: "ProjectMembers");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IdeaDiscovery.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddTranslationState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Text",
                table: "MessageTranslations",
                type: "TEXT",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "TEXT");

            migrationBuilder.AddColumn<int>(
                name: "Attempts",
                table: "MessageTranslations",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "FailureReason",
                table: "MessageTranslations",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "State",
                table: "MessageTranslations",
                type: "TEXT",
                nullable: false,
                defaultValue: "Done");

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedAt",
                table: "MessageTranslations",
                type: "TEXT",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.CreateIndex(
                name: "IX_MessageTranslations_UpdatedAt",
                table: "MessageTranslations",
                column: "UpdatedAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_MessageTranslations_UpdatedAt",
                table: "MessageTranslations");

            migrationBuilder.DropColumn(
                name: "Attempts",
                table: "MessageTranslations");

            migrationBuilder.DropColumn(
                name: "FailureReason",
                table: "MessageTranslations");

            migrationBuilder.DropColumn(
                name: "State",
                table: "MessageTranslations");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "MessageTranslations");

            migrationBuilder.AlterColumn<string>(
                name: "Text",
                table: "MessageTranslations",
                type: "TEXT",
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "TEXT",
                oldNullable: true);
        }
    }
}

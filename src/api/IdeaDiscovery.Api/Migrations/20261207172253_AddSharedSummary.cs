using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IdeaDiscovery.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddSharedSummary : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SummaryStatements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProjectId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ConversationId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Group = table.Column<string>(type: "TEXT", nullable: false),
                    TextEn = table.Column<string>(type: "TEXT", nullable: false),
                    TextTr = table.Column<string>(type: "TEXT", nullable: false),
                    Source = table.Column<string>(type: "TEXT", nullable: false),
                    Version = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedById = table.Column<Guid>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ConfirmedById = table.Column<Guid>(type: "TEXT", nullable: true),
                    ConfirmedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    RemovedById = table.Column<Guid>(type: "TEXT", nullable: true),
                    RemovedAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SummaryStatements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SummaryStatements_Conversations_ConversationId",
                        column: x => x.ConversationId,
                        principalTable: "Conversations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SummaryStatements_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SummaryStatements_Users_ConfirmedById",
                        column: x => x.ConfirmedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SummaryStatements_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SummaryStatements_Users_RemovedById",
                        column: x => x.RemovedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SummaryReactions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    StatementId = table.Column<Guid>(type: "TEXT", nullable: false),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", nullable: false),
                    Correction = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    CorrectionLanguage = table.Column<string>(type: "TEXT", maxLength: 16, nullable: true),
                    StatementVersion = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SummaryReactions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SummaryReactions_SummaryStatements_StatementId",
                        column: x => x.StatementId,
                        principalTable: "SummaryStatements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SummaryReactions_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SummaryStatementSpeakers",
                columns: table => new
                {
                    StatementId = table.Column<Guid>(type: "TEXT", nullable: false),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SummaryStatementSpeakers", x => new { x.StatementId, x.UserId });
                    table.ForeignKey(
                        name: "FK_SummaryStatementSpeakers_SummaryStatements_StatementId",
                        column: x => x.StatementId,
                        principalTable: "SummaryStatements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SummaryStatementSpeakers_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SummaryStatementVersions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    StatementId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Version = table.Column<int>(type: "INTEGER", nullable: false),
                    TextEn = table.Column<string>(type: "TEXT", nullable: false),
                    TextTr = table.Column<string>(type: "TEXT", nullable: false),
                    ChangedById = table.Column<Guid>(type: "TEXT", nullable: false),
                    ChangedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ConversationId = table.Column<Guid>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SummaryStatementVersions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SummaryStatementVersions_Conversations_ConversationId",
                        column: x => x.ConversationId,
                        principalTable: "Conversations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SummaryStatementVersions_SummaryStatements_StatementId",
                        column: x => x.StatementId,
                        principalTable: "SummaryStatements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SummaryStatementVersions_Users_ChangedById",
                        column: x => x.ChangedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SummaryReactions_StatementId_UserId",
                table: "SummaryReactions",
                columns: new[] { "StatementId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SummaryReactions_UserId",
                table: "SummaryReactions",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_SummaryStatements_ConfirmedById",
                table: "SummaryStatements",
                column: "ConfirmedById");

            migrationBuilder.CreateIndex(
                name: "IX_SummaryStatements_ConversationId",
                table: "SummaryStatements",
                column: "ConversationId");

            migrationBuilder.CreateIndex(
                name: "IX_SummaryStatements_CreatedById",
                table: "SummaryStatements",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_SummaryStatements_ProjectId",
                table: "SummaryStatements",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_SummaryStatements_RemovedById",
                table: "SummaryStatements",
                column: "RemovedById");

            migrationBuilder.CreateIndex(
                name: "IX_SummaryStatementSpeakers_UserId",
                table: "SummaryStatementSpeakers",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_SummaryStatementVersions_ChangedById",
                table: "SummaryStatementVersions",
                column: "ChangedById");

            migrationBuilder.CreateIndex(
                name: "IX_SummaryStatementVersions_ConversationId",
                table: "SummaryStatementVersions",
                column: "ConversationId");

            migrationBuilder.CreateIndex(
                name: "IX_SummaryStatementVersions_StatementId_Version",
                table: "SummaryStatementVersions",
                columns: new[] { "StatementId", "Version" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SummaryReactions");

            migrationBuilder.DropTable(
                name: "SummaryStatementSpeakers");

            migrationBuilder.DropTable(
                name: "SummaryStatementVersions");

            migrationBuilder.DropTable(
                name: "SummaryStatements");
        }
    }
}

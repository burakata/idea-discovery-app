using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IdeaDiscovery.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddSummaryProposals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SummaryProposalRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProjectId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ConversationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    RequestedById = table.Column<Guid>(type: "TEXT", nullable: true),
                    State = table.Column<string>(type: "TEXT", nullable: false),
                    Attempts = table.Column<int>(type: "INTEGER", nullable: false),
                    PromptVersion = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    SeenSequence = table.Column<int>(type: "INTEGER", nullable: false),
                    FailureReason = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SummaryProposalRuns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SummaryProposalRuns_Conversations_ConversationId",
                        column: x => x.ConversationId,
                        principalTable: "Conversations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SummaryProposalRuns_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SummaryProposalRuns_Users_RequestedById",
                        column: x => x.RequestedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SummaryStatementSources",
                columns: table => new
                {
                    StatementId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MessageId = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SummaryStatementSources", x => new { x.StatementId, x.MessageId });
                    table.ForeignKey(
                        name: "FK_SummaryStatementSources_Messages_MessageId",
                        column: x => x.MessageId,
                        principalTable: "Messages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SummaryStatementSources_SummaryStatements_StatementId",
                        column: x => x.StatementId,
                        principalTable: "SummaryStatements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SummaryProposals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    RunId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProjectId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Position = table.Column<int>(type: "INTEGER", nullable: false),
                    Action = table.Column<string>(type: "TEXT", nullable: false),
                    Group = table.Column<string>(type: "TEXT", nullable: false),
                    TextEn = table.Column<string>(type: "TEXT", nullable: false),
                    TextTr = table.Column<string>(type: "TEXT", nullable: false),
                    OriginalTextEn = table.Column<string>(type: "TEXT", nullable: false),
                    OriginalTextTr = table.Column<string>(type: "TEXT", nullable: false),
                    StatementId = table.Column<Guid>(type: "TEXT", nullable: true),
                    StatementVersion = table.Column<int>(type: "INTEGER", nullable: true),
                    StatementUpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    State = table.Column<string>(type: "TEXT", nullable: false),
                    DecidedById = table.Column<Guid>(type: "TEXT", nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ResultStatementId = table.Column<Guid>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SummaryProposals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SummaryProposals_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SummaryProposals_SummaryProposalRuns_RunId",
                        column: x => x.RunId,
                        principalTable: "SummaryProposalRuns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SummaryProposals_SummaryStatements_ResultStatementId",
                        column: x => x.ResultStatementId,
                        principalTable: "SummaryStatements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SummaryProposals_SummaryStatements_StatementId",
                        column: x => x.StatementId,
                        principalTable: "SummaryStatements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SummaryProposals_Users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SummaryProposalSources",
                columns: table => new
                {
                    ProposalId = table.Column<Guid>(type: "TEXT", nullable: false),
                    MessageId = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SummaryProposalSources", x => new { x.ProposalId, x.MessageId });
                    table.ForeignKey(
                        name: "FK_SummaryProposalSources_Messages_MessageId",
                        column: x => x.MessageId,
                        principalTable: "Messages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SummaryProposalSources_SummaryProposals_ProposalId",
                        column: x => x.ProposalId,
                        principalTable: "SummaryProposals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SummaryProposalRuns_ConversationId",
                table: "SummaryProposalRuns",
                column: "ConversationId");

            migrationBuilder.CreateIndex(
                name: "IX_SummaryProposalRuns_ProjectId_CreatedAt",
                table: "SummaryProposalRuns",
                columns: new[] { "ProjectId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_SummaryProposalRuns_ProjectId_Open",
                table: "SummaryProposalRuns",
                column: "ProjectId",
                unique: true,
                filter: "\"State\" IN ('Queued', 'Drafting')");

            migrationBuilder.CreateIndex(
                name: "IX_SummaryProposalRuns_RequestedById",
                table: "SummaryProposalRuns",
                column: "RequestedById");

            migrationBuilder.CreateIndex(
                name: "IX_SummaryProposalRuns_State",
                table: "SummaryProposalRuns",
                column: "State");

            migrationBuilder.CreateIndex(
                name: "IX_SummaryProposals_DecidedById",
                table: "SummaryProposals",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_SummaryProposals_ProjectId_State",
                table: "SummaryProposals",
                columns: new[] { "ProjectId", "State" });

            migrationBuilder.CreateIndex(
                name: "IX_SummaryProposals_ResultStatementId",
                table: "SummaryProposals",
                column: "ResultStatementId");

            migrationBuilder.CreateIndex(
                name: "IX_SummaryProposals_RunId",
                table: "SummaryProposals",
                column: "RunId");

            migrationBuilder.CreateIndex(
                name: "IX_SummaryProposals_StatementId",
                table: "SummaryProposals",
                column: "StatementId");

            migrationBuilder.CreateIndex(
                name: "IX_SummaryProposalSources_MessageId",
                table: "SummaryProposalSources",
                column: "MessageId");

            migrationBuilder.CreateIndex(
                name: "IX_SummaryStatementSources_MessageId",
                table: "SummaryStatementSources",
                column: "MessageId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SummaryProposalSources");

            migrationBuilder.DropTable(
                name: "SummaryStatementSources");

            migrationBuilder.DropTable(
                name: "SummaryProposals");

            migrationBuilder.DropTable(
                name: "SummaryProposalRuns");
        }
    }
}

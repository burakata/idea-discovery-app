using IdeaDiscovery.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IdeaDiscovery.Api.Tests;

// One project with a row in every table that holds project data, so a deletion that forgets a
// table leaves something to be found.
public static class DeletionTestSupport
{
    public sealed record Seeded(Guid Project, Guid Owner, Guid Conversation, Guid OwnerMessage, Guid SummaryRun, string Title);

    public static Seeded SeedEverything(this RoomsFactory f, string tag)
    {
        var consultant = f.ConsultantId();
        var owner = f.SeedOwner($"{tag}@example.test", $"Owner {tag}");
        var project = f.SeedProject($"{tag} idea");
        return f.WithDb(db =>
        {
            var now = f.Now;
            T Add<T>(T row) where T : class
            {
                db.Add(row);
                db.SaveChanges();
                return row;
            }
            db.Projects.Single(p => p.Id == project).TitleTr = $"{tag} fikir";
            foreach (var (user, role) in new[] { (consultant, MemberRole.Consultant), (owner, MemberRole.Owner) })
                Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = project, UserId = user, Role = role, JoinedAt = now });
            var invitation = Add(new Invitation
            {
                Id = Guid.NewGuid(), ProjectId = project, Email = $"{tag}@example.test", DisplayName = tag, CreatedById = consultant,
                CreatedAt = now, ExpiresAt = now.AddDays(7), AcceptedAt = now, AcceptedUserId = owner,
            });
            Add(new SignInToken
            {
                Id = Guid.NewGuid(), TokenHash = "inv-" + tag, Purpose = TokenPurpose.Invitation, InvitationId = invitation.Id,
                CreatedAt = now, ExpiresAt = now.AddDays(1),
            });
            Add(new UserSession { Id = Guid.NewGuid(), UserId = owner, CreatedAt = now, ExpiresAt = now.AddDays(30), LastSeenAt = now });
            var request = Add(new JoinRequest
            {
                Id = Guid.NewGuid(), ProjectId = project, Name = "Typed " + tag, SecretHash = "s", CreatedAt = now, ExpiresAt = now.AddDays(1),
            });
            Add(new ProjectInstructionVersion { Id = Guid.NewGuid(), ProjectId = project, Number = 1, TextEn = "x", TextTr = "x", CreatedAt = now, CreatedById = consultant });
            Add(new ProjectImage { ProjectId = project, Bytes = [1, 2, 3], Width = 1, Height = 1, UpdatedAt = now, Version = "v" });
            var talk = Add(new Conversation
            {
                Id = Guid.NewGuid(), ProjectId = project, Number = 1, State = ConversationState.Active, StartedAt = now, StartedById = consultant,
            });
            Add(new OutputVersion
            {
                Id = Guid.NewGuid(), ProjectId = project, Kind = OutputKind.JobFlow, Number = 1, ContentJson = "{}", State = OutputState.Approved,
                ConversationId = talk.Id, CreatedById = consultant, CreatedAt = now,
            });
            // A message and its translation are saved together, so the running translation worker finds
            // nothing to do and adds no row of its own between two readings.
            Message Said(Message said)
            {
                db.Add(new MessageTranslation { Id = Guid.NewGuid(), MessageId = said.Id, Language = "tr", Text = "t", CreatedAt = now, UpdatedAt = now });
                return Add(said);
            }
            var asked = Said(new Message
            {
                Id = Guid.NewGuid(), ConversationId = talk.Id, Sequence = 1, AuthorKind = MessageAuthorKind.Assistant, Text = "Which?", CreatedAt = now,
            });
            var question = Add(new Question { Id = Guid.NewGuid(), ProjectId = project, ConversationId = talk.Id, MessageId = asked.Id, CreatedAt = now });
            var option = Add(new QuestionOption { Id = Guid.NewGuid(), QuestionId = question.Id, Kind = QuestionOptionKind.Given, TextEn = "a", TextTr = "a" });
            var message = Said(new Message
            {
                Id = Guid.NewGuid(), ConversationId = talk.Id, Sequence = 2, AuthorId = owner, Text = "words of " + tag, CreatedAt = now,
                AnswersOptionId = option.Id,
            });
            var agentRun = Add(new AgentRun
            {
                Id = Guid.NewGuid(), ProjectId = project, ConversationId = talk.Id, Role = AgentRole.ClarityReviewer, State = AgentRunState.Done,
                RequestedById = consultant, CreatedAt = now, UpdatedAt = now,
            });
            Add(new AgentRunSource { RunId = agentRun.Id, MessageId = message.Id });
            Add(new LeadDraft
            {
                Id = Guid.NewGuid(), ProjectId = project, ConversationId = talk.Id, State = LeadDraftState.Ready, AnswersMessageId = message.Id,
                AgentRunId = agentRun.Id, Text = "d", OriginalText = "d", CreatedAt = now, UpdatedAt = now,
            });
            var statement = Add(new SummaryStatement
            {
                Id = Guid.NewGuid(), ProjectId = project, ConversationId = talk.Id, Group = SummaryGroup.Early, TextEn = "s", TextTr = "s",
                Version = 1, CreatedById = consultant, CreatedAt = now, UpdatedAt = now,
            });
            Add(new SummaryStatementVersion
            {
                Id = Guid.NewGuid(), StatementId = statement.Id, Version = 1, TextEn = "s", TextTr = "s", ChangedById = consultant,
                ChangedAt = now, ConversationId = talk.Id,
            });
            Add(new SummaryStatementSpeaker { StatementId = statement.Id, UserId = owner });
            Add(new SummaryStatementSource { StatementId = statement.Id, MessageId = message.Id });
            var reaction = new SummaryReaction
            {
                Id = Guid.NewGuid(), StatementId = statement.Id, UserId = owner, Kind = SummaryReactionKind.NotRight, Correction = "no",
                CorrectionLanguage = "en", StatementVersion = 1, CreatedAt = now, UpdatedAt = now,
            };
            db.Add(new SummaryCorrectionTranslation { Id = Guid.NewGuid(), ReactionId = reaction.Id, Language = "tr", Text = "h", CreatedAt = now, UpdatedAt = now });
            Add(reaction);
            // Drafting: the worker is waiting for the model.
            var run = Add(new SummaryProposalRun
            {
                Id = Guid.NewGuid(), ProjectId = project, ConversationId = talk.Id, State = SummaryProposalRunState.Drafting,
                RequestedById = consultant, CreatedAt = now, UpdatedAt = now,
            });
            var proposal = Add(new SummaryProposal
            {
                Id = Guid.NewGuid(), RunId = run.Id, ProjectId = project, State = SummaryProposalState.Ready, TextEn = "p", TextTr = "p", CreatedAt = now,
            });
            Add(new SummaryProposalSource { ProposalId = proposal.Id, MessageId = message.Id });
            Add(new TranslationSpend { Id = Guid.NewGuid(), UserId = owner, Attempts = 1, At = now });
            Add(new AuditEvent
            {
                Id = Guid.NewGuid(), Action = "member_added", ActorUserId = consultant, ProjectId = project, Details = $"user:{owner} to:hash{tag}", CreatedAt = now,
            });
            Add(new AuditEvent
            {
                Id = Guid.NewGuid(), Action = "join_requested", ProjectId = project, Details = $"request:{request.Id}", IpAddress = "203.0.113.1", CreatedAt = now,
            });
            return new Seeded(project, owner, talk.Id, message.Id, run.Id, $"{tag} idea");
        });
    }

    // Every row of every table of the model, as one string per row.
    public static Dictionary<string, List<string>> Rows(this RoomsFactory f) => f.WithDb(db =>
    {
        db.Database.OpenConnection();
        var tables = new Dictionary<string, List<string>>();
        foreach (var table in db.Model.GetEntityTypes().Select(t => t.GetTableName()!).Distinct())
        {
            using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = $"SELECT * FROM \"{table}\"";
            using var reader = command.ExecuteReader();
            var rows = new List<string>();
            while (reader.Read())
                rows.Add(string.Join('|', Enumerable.Range(0, reader.FieldCount).Select(i =>
                    reader.IsDBNull(i) ? "<null>" : reader.GetValue(i) is byte[] bytes ? Convert.ToHexString(bytes) : Convert.ToString(reader.GetValue(i)))));
            rows.Sort(StringComparer.Ordinal);
            tables[table] = rows;
        }
        return tables;
    });
}

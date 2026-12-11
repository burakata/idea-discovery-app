using System.Text;
using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Outputs;
using IdeaDiscovery.Api.Lead;
using Microsoft.EntityFrameworkCore;
using static IdeaDiscovery.Api.Lead.LeadContext;

namespace IdeaDiscovery.Api.Summary;

// What the model is shown for one summary run (PRD section 10, minimum context): the project's
// title and introduction, the current summary (every statement that is not removed, each with a
// short ref, its group, both wordings and the owners' reactions by name), then the run's
// conversation in the same escaped message blocks the Lead gets, then how to answer. Nothing
// else: no email addresses, no drafts, no other project or conversation, no private notes.
// Every query is scoped by the project (and the conversation).
public static class SummaryContext
{
    public sealed record Built(
        string Text,
        // "S1", "S2" ...: the statements in the order the summary read shows them.
        IReadOnlyDictionary<string, SummaryProposalOutput.StatementRef> Statements,
        // The numbers of the people's messages in the blocks sent.
        IReadOnlySet<int> Messages,
        int LastSequence,
        int? InstructionsVersion);

    public static async Task<Built?> BuildAsync(AppDbContext db, Guid projectId, Guid conversationId, CancellationToken ct)
    {
        var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(p => p.Id == projectId, ct);
        if (project is null) return null;
        var window = await LoadWindowAsync(db, projectId, conversationId, ct);
        if (window is null) return null;

        var text = new StringBuilder();
        var instructions = await LoadInstructionsAsync(db, projectId, ct);
        AppendProject(text, project, instructions);
        text.Append(await ApprovedOutputs.BlockAsync(db, projectId, window.Number, ct));
        var refs = await AppendSummaryAsync(db, projectId, text, ct);
        AppendMessages(text, window);
        text.AppendLine("Answer with the JSON object only, as your instructions describe. Use the statement refs and message numbers above.");

        var people = window.Sent.Where(r => r.AuthorKind == MessageAuthorKind.Person).Select(r => r.Sequence).ToHashSet();
        return new Built(text.ToString(), refs, people, window.LastSequence, instructions?.Number);
    }

    // The current summary as the model reads it: every statement that is not removed, in the order
    // the summary read shows them. Returns the refs ("S1" ...) so an answer can name a statement.
    // Shared with the specialists' context, so both show the summary the same way.
    internal static async Task<Dictionary<string, SummaryProposalOutput.StatementRef>> AppendSummaryAsync(
        AppDbContext db, Guid projectId, StringBuilder text, CancellationToken ct)
    {
        // The same order as the summary read, so "S2" is the second statement the owners see.
        var statements = await db.SummaryStatements.AsNoTracking()
            .Where(s => s.ProjectId == projectId && s.RemovedAt == null)
            .OrderBy(s => s.CreatedAt).ThenBy(s => s.Id).ToListAsync(ct);
        var ids = statements.Select(s => s.Id).ToList();
        var reactions = await db.SummaryReactions.AsNoTracking()
            .Where(r => ids.Contains(r.StatementId)).OrderBy(r => r.CreatedAt).ThenBy(r => r.Id).ToListAsync(ct);
        var reactorIds = reactions.Select(r => r.UserId).Distinct().ToList();
        var speakers = await db.SummaryStatementSpeakers.AsNoTracking()
            .Where(x => ids.Contains(x.StatementId)).ToListAsync(ct);
        var peopleIds = reactorIds.Concat(speakers.Select(x => x.UserId)).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => peopleIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);

        text.AppendLine("<summary>");
        var refs = new Dictionary<string, SummaryProposalOutput.StatementRef>();
        for (var i = 0; i < statements.Count; i++)
        {
            var s = statements[i];
            var reference = $"S{i + 1}";
            refs[reference] = new SummaryProposalOutput.StatementRef(s.Id, s.Group, s.Version, s.UpdatedAt);
            // Who said it: the owners named on the statement, as Burak entered or approved them.
            var saidBy = string.Join(", ", speakers.Where(x => x.StatementId == s.Id)
                .Select(x => names.GetValueOrDefault(x.UserId))
                .Select(n => string.IsNullOrWhiteSpace(n) ? FormerParticipant : n).Order(StringComparer.Ordinal));
            var said = saidBy.Length == 0 ? "" : $" said_by=\"{EscapeAttribute(saidBy)}\"";
            text.AppendLine($"<statement ref=\"{reference}\" group=\"{EscapeAttribute(s.Group.ToString().ToLowerInvariant())}\"{said}>");
            foreach (var language in Languages.All)
                text.AppendLine($"Text ({language}): {EscapeText(s.Text(language))}");
            foreach (var r in reactions.Where(r => r.StatementId == s.Id))
            {
                var name = names.GetValueOrDefault(r.UserId);
                var who = string.IsNullOrWhiteSpace(name) ? FormerParticipant : name;
                var kind = r.Kind == SummaryReactionKind.Right ? "right" : "not right";
                // A reaction to an older wording says so, so it is not read as a verdict on this one.
                var earlier = r.StatementVersion == s.Version ? "" : " about=\"an earlier wording\"";
                var open = $"<reaction person=\"{EscapeAttribute(who)}\" kind=\"{kind}\"{earlier}";
                text.AppendLine(r.Correction is null ? $"{open}/>" : $"{open}>");
                if (r.Correction is not null)
                {
                    text.AppendLine(EscapeText(r.Correction));
                    text.AppendLine("</reaction>");
                }
            }
            text.AppendLine("</statement>");
        }
        text.AppendLine("</summary>");
        return refs;
    }
}

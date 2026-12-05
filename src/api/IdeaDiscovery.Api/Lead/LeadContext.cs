using System.Text;
using IdeaDiscovery.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IdeaDiscovery.Api.Lead;

// What the model is shown for one draft (PRD section 10, minimum context; decision R11):
// the project's title and introduction in every language, then the current
// conversation's messages in order, then which language to write in. Nothing else:
// no email addresses, no other conversation, no other project, no drafts and no
// private notes. Every query is scoped by the project and the conversation.
public static class LeadContext
{
    public const string AssistantName = "AI assistant";
    public const string FormerParticipant = "Former participant";

    public sealed record Built(string Text, int LastSequence);

    public static async Task<Built?> BuildAsync(
        AppDbContext db, Guid projectId, Guid conversationId, string language, CancellationToken ct)
    {
        var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(p => p.Id == projectId, ct);
        if (project is null) return null;

        var rows = await (
            from m in db.Messages.AsNoTracking()
            join c in db.Conversations on m.ConversationId equals c.Id
            join u in db.Users on m.AuthorId equals (Guid?)u.Id into authors
            from author in authors.DefaultIfEmpty()
            join pm in db.ProjectMembers.Where(x => x.ProjectId == projectId) on m.AuthorId equals (Guid?)pm.UserId into members
            from member in members.DefaultIfEmpty()
            where c.ProjectId == projectId && m.ConversationId == conversationId
            orderby m.Sequence
            select new
            {
                m.Sequence, m.AuthorKind, Name = author == null ? null : author.DisplayName,
                Role = member == null ? (MemberRole?)null : member.Role, m.Language, m.Text,
            }).ToListAsync(ct);

        var text = new StringBuilder();
        text.AppendLine("PROJECT");
        foreach (var code in Languages.All)
        {
            text.AppendLine($"Title ({code}): {project.Title(code)}");
            text.AppendLine($"Introduction ({code}): {project.Intro(code)}");
        }
        text.AppendLine();
        text.AppendLine("DISCUSSION, oldest message first");
        if (rows.Count == 0) text.AppendLine("(no messages yet)");
        foreach (var r in rows)
        {
            var (name, role) = r.AuthorKind == MessageAuthorKind.Assistant
                ? (AssistantName, "assistant")
                : (string.IsNullOrWhiteSpace(r.Name) ? FormerParticipant : r.Name,
                   r.Role is { } known ? known.ToString().ToLowerInvariant() : "former participant");
            text.AppendLine();
            text.AppendLine($"Message {r.Sequence} | {name} | {role} | {r.Language}");
            text.AppendLine(r.Text);
        }
        text.AppendLine();
        text.AppendLine($"Write your reply in the language with the code \"{language}\".");
        return new Built(text.ToString(), rows.Count == 0 ? 0 : rows[^1].Sequence);
    }
}

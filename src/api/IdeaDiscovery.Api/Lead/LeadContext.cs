using System.Text;
using IdeaDiscovery.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IdeaDiscovery.Api.Lead;

// What the model is shown for one draft (PRD section 10, minimum context; decision R11):
// the project's title and introduction in every language, which discussion this is,
// then the current conversation's newest messages in order (each in its own marked
// block, so a message can never pass for another speaker or for an instruction), then
// which language to write in. Nothing else: no email addresses, no other conversation,
// no other project, no drafts and no private notes. Every query is scoped by the
// project and the conversation.
public static class LeadContext
{
    public const string AssistantName = "AI assistant";
    public const string FormerParticipant = "Former participant";

    // The newest messages whose text (plus the tag allowance below) adds up to at most this many characters are sent;
    // the newest message is always sent, however long. This stops one flooded
    // conversation from making every draft huge.
    public const int MaxMessageCharacters = 60_000;

    // Each message also costs this many characters of the budget for its tag line (number,
    // writer, role, language), so many tiny messages cannot grow the context without limit.
    public const int MessageTagAllowance = 120;

    public sealed record Built(string Text, int LastSequence);

    public static async Task<Built?> BuildAsync(
        AppDbContext db, Guid projectId, Guid conversationId, string language, CancellationToken ct,
        Guid? calledByMessageId = null)
    {
        var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(p => p.Id == projectId, ct);
        if (project is null) return null;
        var number = await db.Conversations.AsNoTracking()
            .Where(c => c.Id == conversationId && c.ProjectId == projectId)
            .Select(c => (int?)c.Number).SingleOrDefaultAsync(ct);
        if (number is null) return null;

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
                m.Id, m.Sequence, m.AuthorKind, Name = author == null ? null : author.DisplayName,
                Role = member == null ? (MemberRole?)null : member.Role, m.Language, m.Text,
            }).ToListAsync(ct);

        // The budget counts the text as it is sent, after escaping.
        var escaped = rows.Select(r => EscapeText(r.Text)).ToList();

        // Walk back from the newest message while the budget lasts; the newest always stays.
        var first = rows.Count;
        var used = 0;
        while (first > 0)
        {
            var length = escaped[first - 1].Length + MessageTagAllowance;
            if (first < rows.Count && used + length > MaxMessageCharacters) break;
            used += length;
            first--;
        }
        var leftOut = first;

        var text = new StringBuilder();
        text.AppendLine("<project>");
        foreach (var code in Languages.All)
        {
            text.AppendLine($"Title ({code}): {EscapeText(project.Title(code))}");
            text.AppendLine($"Introduction ({code}): {EscapeText(project.Intro(code))}");
        }
        text.AppendLine("</project>");
        text.AppendLine($"<discussion number=\"{number}\"/>");
        if (leftOut > 0) text.AppendLine($"<earlier_messages_left_out count=\"{leftOut}\"/>");
        for (var i = first; i < rows.Count; i++)
        {
            var r = rows[i];
            var (name, role) = r.AuthorKind == MessageAuthorKind.Assistant
                ? (AssistantName, "assistant")
                : (string.IsNullOrWhiteSpace(r.Name) ? FormerParticipant : r.Name,
                   r.Role is { } known ? known.ToString().ToLowerInvariant() : "former participant");
            text.AppendLine($"<message number=\"{r.Sequence}\" writer=\"{EscapeAttribute(name)}\" role=\"{EscapeAttribute(role)}\" language=\"{EscapeAttribute(r.Language)}\">");
            text.AppendLine(escaped[i]);
            text.AppendLine("</message>");
        }
        // A member called the Lead with @Lead: say who, so the reply goes to them. The name is
        // escaped like every other name.
        var caller = rows.FirstOrDefault(r => r.Id == calledByMessageId && r.AuthorKind == MessageAuthorKind.Person);
        if (caller is not null)
            text.AppendLine($"<called_by writer=\"{EscapeAttribute(string.IsNullOrWhiteSpace(caller.Name) ? FormerParticipant : caller.Name)}\" message=\"{caller.Sequence}\"/>");
        text.AppendLine($"Write your reply in the language with the code \"{language}\".");
        return new Built(text.ToString(), rows.Count == 0 ? 0 : rows[^1].Sequence);
    }

    // So that no text can close its block or open another. Quotation marks in text stay
    // plain; only attribute values also escape them.
    internal static string EscapeText(string value) =>
        value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

    private static string EscapeAttribute(string value) => EscapeText(value).Replace("\"", "&quot;");
}

using System.Text;
using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Outputs;
using Microsoft.EntityFrameworkCore;

namespace IdeaDiscovery.Api.Lead;

// What the model is shown for one draft (PRD section 10, minimum context; decision R11):
// the project's title and introduction in every language, then Burak's instructions for
// the project (only when review is required), what he has approved for it
// (ApprovedOutputs: the snapshot, the job flow, this discussion's guide), which discussion this is,
// then the current conversation's newest messages in order (each in its own marked
// block, so a message can never pass for another speaker or for an instruction), then
// which language to write in. Nothing else: no email addresses, no other conversation,
// no other project, no drafts and no private notes. Every query is scoped by the
// project and the conversation. The summary suggestions' context (SummaryContext) is
// built from the same project block and message blocks.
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

    public sealed record Built(string Text, int LastSequence, int? InstructionsVersion);

    internal sealed record MessageRow(
        Guid Id, int Sequence, MessageAuthorKind AuthorKind, string? Name, MemberRole? Role, string Language, string Text,
        Guid? AnswersOptionId = null);

    // A conversation's messages and how many of the oldest the budget leaves out.
    // `Options` are the question's options by the id of the assistant message that asks it (in order);
    // `Chosen` finds an option by id, for an answering message.
    internal sealed record Window(
        int Number, List<MessageRow> Rows, int LeftOut,
        Dictionary<Guid, List<QuestionOption>> Options, Dictionary<Guid, QuestionOption> Chosen)
    {
        public IEnumerable<MessageRow> Sent => Rows.Skip(LeftOut);
        public int LastSequence => Rows.Count == 0 ? 0 : Rows[^1].Sequence;
    }

    public static async Task<Built?> BuildAsync(
        AppDbContext db, Guid projectId, Guid conversationId, string language, CancellationToken ct,
        Guid? calledByMessageId = null, IReadOnlyList<string>? facilitator = null, bool requiresReview = true)
    {
        var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(p => p.Id == projectId, ct);
        if (project is null) return null;
        var window = await LoadWindowAsync(db, projectId, conversationId, ct);
        if (window is null) return null;

        var text = new StringBuilder();
        // A model whose words can go straight to owners must never receive private project text.
        var instructions = requiresReview ? await LoadInstructionsAsync(db, projectId, ct) : null;
        AppendProject(text, project, instructions);
        text.Append(await ApprovedOutputs.BlockAsync(db, projectId, window.Number, ct, includeQuestions: requiresReview));
        AppendMessages(text, window);
        // A member called the Lead with @Lead: say who, so the reply goes to them. The name is
        // escaped like every other name.
        var caller = window.Rows.FirstOrDefault(r => r.Id == calledByMessageId && r.AuthorKind == MessageAuthorKind.Person);
        if (caller is not null)
            text.AppendLine($"<called_by writer=\"{EscapeAttribute(string.IsNullOrWhiteSpace(caller.Name) ? FormerParticipant : caller.Name)}\" message=\"{caller.Sequence}\"/>");
        // Burak's facilitator instructions for this request (a command, and "stay high-level" while it is on).
        foreach (var block in facilitator ?? []) text.AppendLine(block);
        text.AppendLine($"Write your reply in the language with the code \"{language}\".");
        return new Built(text.ToString(), window.LastSequence, instructions?.Number);
    }

    // The conversation's messages in order, and how many of the oldest the budget leaves
    // out; null when the conversation is not this project's.
    internal static async Task<Window?> LoadWindowAsync(
        AppDbContext db, Guid projectId, Guid conversationId, CancellationToken ct)
    {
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
            select new MessageRow(
                m.Id, m.Sequence, m.AuthorKind, author == null ? null : author.DisplayName,
                member == null ? (MemberRole?)null : member.Role, m.Language, m.Text, m.AnswersOptionId)).ToListAsync(ct);

        // The multiple-choice questions of this conversation, scoped like the messages.
        var questions = await (
            from q in db.Questions.AsNoTracking()
            join o in db.QuestionOptions on q.Id equals o.QuestionId
            where q.ProjectId == projectId && q.ConversationId == conversationId
            orderby o.Position
            select new { q.MessageId, Option = o }).ToListAsync(ct);
        var options = questions.GroupBy(x => x.MessageId).ToDictionary(g => g.Key, g => g.Select(x => x.Option).ToList());
        var chosen = questions.ToDictionary(x => x.Option.Id, x => x.Option);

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
        return new Window(number.Value, rows, first, options, chosen);
    }

    // The project's current instructions, only when they have any text; else null.
    internal static async Task<ProjectInstructionVersion?> LoadInstructionsAsync(
        AppDbContext db, Guid projectId, CancellationToken ct)
    {
        var current = await IdeaDiscovery.Api.Projects.ProjectInstructions.CurrentAsync(db, projectId, ct);
        return current is { HasText: true } ? current : null;
    }

    internal static void AppendProject(StringBuilder text, Project project, ProjectInstructionVersion? instructions)
    {
        text.AppendLine("<project>");
        foreach (var code in Languages.All)
        {
            text.AppendLine($"Title ({code}): {EscapeText(project.Title(code))}");
            text.AppendLine($"Introduction ({code}): {EscapeText(project.Intro(code))}");
        }
        text.AppendLine("</project>");
        // Burak's background and guidance, escaped like any text so it cannot close its block.
        if (instructions is null) return;
        text.AppendLine("<project_instructions>");
        foreach (var code in Languages.All)
            text.AppendLine($"Instructions ({code}): {EscapeText(instructions.Text(code))}");
        text.AppendLine("</project_instructions>");
    }

    // Which discussion this is, a note when the oldest messages were left out, and the
    // messages that fit, each in its own block.
    internal static void AppendMessages(StringBuilder text, Window window)
    {
        text.AppendLine($"<discussion number=\"{window.Number}\"/>");
        if (window.LeftOut > 0) text.AppendLine($"<earlier_messages_left_out count=\"{window.LeftOut}\"/>");
        foreach (var r in window.Sent)
        {
            var (name, role) = r.AuthorKind == MessageAuthorKind.Assistant
                ? (AssistantName, "assistant")
                : (string.IsNullOrWhiteSpace(r.Name) ? FormerParticipant : r.Name,
                   r.Role is { } known ? known.ToString().ToLowerInvariant() : "former participant");
            text.AppendLine($"<message number=\"{r.Sequence}\" writer=\"{EscapeAttribute(name)}\" role=\"{EscapeAttribute(role)}\" language=\"{EscapeAttribute(r.Language)}\">");
            text.AppendLine(EscapeText(r.Text));
            AppendQuestion(text, window, r);
            text.AppendLine("</message>");
        }
    }

    // A question's options, and which option an answer chose, as labels only: the prompts say what
    // they mean. Option texts are escaped like message text.
    private static void AppendQuestion(StringBuilder text, Window window, MessageRow r)
    {
        if (window.Options.TryGetValue(r.Id, out var options))
        {
            text.AppendLine("<offered_options>");
            foreach (var option in options) text.AppendLine($"- {EscapeText(OptionLabel(option, r.Language))}");
            text.AppendLine("</offered_options>");
        }
        if (r.AnswersOptionId is { } id && window.Chosen.TryGetValue(id, out var chosen))
            text.AppendLine(chosen.Kind == QuestionOptionKind.NotDecided
                ? "<chose_option kind=\"notDecided\">Not decided</chose_option>"
                : $"<chose_option>{EscapeText(OptionLabel(chosen, r.Language))}</chose_option>");
    }

    // The two options the app adds have no text of their own.
    private static string OptionLabel(QuestionOption option, string language) => option.Kind switch
    {
        QuestionOptionKind.SomethingElse => "Something else",
        QuestionOptionKind.NotDecided => "Not decided",
        _ => option.Text(language) ?? "",
    };

    // So that no text can close its block or open another. Quotation marks in text stay
    // plain; only attribute values also escape them.
    internal static string EscapeText(string value) =>
        value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

    internal static string EscapeAttribute(string value) => EscapeText(value).Replace("\"", "&quot;");
}

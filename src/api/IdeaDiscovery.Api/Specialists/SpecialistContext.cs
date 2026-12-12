using System.Text;
using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Outputs;
using IdeaDiscovery.Api.Summary;
using Microsoft.EntityFrameworkCore;
using static IdeaDiscovery.Api.Lead.LeadContext;

namespace IdeaDiscovery.Api.Specialists;

// What the model is shown for one specialist run (PRD section 10, minimum context). The Clarity
// Reviewer gets the project, Burak's instructions, the current summary and the run's conversation;
// the Domain Specialist gets the project, the instructions, the conversation and Burak's topic
// (escaped); a run that drafts an output gets what the reviewer gets, which output, and Burak's focus
// for a comparison (escaped). The blocks
// are the same ones the Lead and the summary runs use. Nothing else: no email
// addresses, no drafts, no earlier run's result, no other project or conversation, no private
// notes. Every query is scoped by the project (and the conversation).
public static class SpecialistContext
{
    public sealed record Built(
        string Text,
        // The numbers of the messages in the blocks sent that a result may cite.
        IReadOnlySet<int> Messages,
        int FirstSequence,
        int LastSequence,
        int LeftOut,
        bool SummaryIncluded,
        int? InstructionsVersion);

    public static async Task<Built?> BuildAsync(
        AppDbContext db, AgentRole role, Guid projectId, Guid conversationId, string? topic, CancellationToken ct,
        string? facilitatorBlock = null)
    {
        var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(p => p.Id == projectId, ct);
        if (project is null) return null;
        var window = await LoadWindowAsync(db, projectId, conversationId, ct);
        if (window is null) return null;

        var text = new StringBuilder();
        var instructions = await LoadInstructionsAsync(db, projectId, ct);
        AppendProject(text, project, instructions);
        text.Append(await ApprovedOutputs.BlockAsync(db, projectId, window.Number, ct));
        var task = DraftTask.Of(role, topic);
        var summary = role != AgentRole.DomainSpecialist || task is not null;
        if (summary) await SummaryContext.AppendSummaryAsync(db, projectId, text, ct);
        AppendMessages(text, window);
        if (!summary) text.AppendLine($"<topic>{EscapeText(topic ?? "")}</topic>");
        if (task is not null)
        {
            var conversation = task.Conversation is { } number ? $" conversation=\"{number}\"" : "";
            text.AppendLine($"<draft_task output=\"{OutputContent.Slug(task.Kind)}\"{conversation}/>");
            if (task.Focus is { } focus) text.AppendLine($"<focus>{EscapeText(focus)}</focus>");
        }
        if (facilitatorBlock is not null) text.AppendLine(facilitatorBlock);
        text.AppendLine("Answer with the JSON object only, as your instructions describe.");
        if (summary) text.AppendLine("Cite only the message numbers above.");

        var sent = window.Sent.ToList();
        // A draft reads the assistant's messages but may not cite them (its prompt): what
        // was "said" is what people wrote.
        var citable = sent.Where(r => task is null || r.AuthorKind != MessageAuthorKind.Assistant);
        return new Built(
            text.ToString(), citable.Select(r => r.Sequence).ToHashSet(),sent.Count == 0 ? 0 : sent[0].Sequence,
            window.LastSequence, window.LeftOut, summary, instructions?.Number);
    }
}

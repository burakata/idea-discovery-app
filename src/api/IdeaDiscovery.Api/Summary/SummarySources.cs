using IdeaDiscovery.Api.Conversations;
using IdeaDiscovery.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IdeaDiscovery.Api.Summary;

// The messages a proposal or a statement rests on, as Burak reads them (A14): the original
// text, never replaced, with the writer and the stored translation into his language beneath.
// Only Burak's routes call this; every query is scoped to the project.
internal static class SummarySources
{
    // The sources of each statement (only the ids that belong to this project are asked for).
    public static async Task<Dictionary<Guid, List<object>>> ReadAsync(
        AppDbContext db, Guid projectId, List<Guid> statementIds, string readerLanguage) =>
        await Group(db, projectId, readerLanguage, (await db.SummaryStatementSources.AsNoTracking()
            .Where(x => statementIds.Contains(x.StatementId)).ToListAsync())
            .Select(x => (x.StatementId, x.MessageId)).ToList());

    // The sources of each proposal.
    public static async Task<Dictionary<Guid, List<object>>> ReadForProposalsAsync(
        AppDbContext db, Guid projectId, List<Guid> proposalIds, string readerLanguage) =>
        await Group(db, projectId, readerLanguage, (await db.SummaryProposalSources.AsNoTracking()
            .Where(x => proposalIds.Contains(x.ProposalId)).ToListAsync())
            .Select(x => (x.ProposalId, x.MessageId)).ToList());

    // Each owner's messages, in conversation and message order.
    private static async Task<Dictionary<Guid, List<object>>> Group(
        AppDbContext db, Guid projectId, string readerLanguage, List<(Guid Owner, Guid Message)> links)
    {
        var messages = await Messages(db, projectId, links.Select(x => x.Message).Distinct().ToList(), readerLanguage);
        return links.GroupBy(x => x.Owner).ToDictionary(
            g => g.Key,
            g => g.Where(x => messages.ContainsKey(x.Message)).Select(x => messages[x.Message])
                .OrderBy(m => m.ConversationNumber).ThenBy(m => m.Number).Select(m => m.Body).ToList());
    }

    private sealed record Described(int ConversationNumber, int Number, object Body);

    private static async Task<Dictionary<Guid, Described>> Messages(
        AppDbContext db, Guid projectId, List<Guid> messageIds, string readerLanguage)
    {
        if (messageIds.Count == 0) return [];
        var rows = await ConversationEndpoints.QueryMessages(
            db, projectId, null, 0, null, messageIds, readerLanguage);
        return rows.ToDictionary(r => r.Id, r => new Described(r.ConversationNumber, r.Sequence, new
        {
            messageId = r.Id,
            conversationNumber = r.ConversationNumber,
            number = r.Sequence,
            authorName = r.DisplayName ?? "",
            authorRole = r.Role?.ToString().ToLowerInvariant() ?? "former participant",
            authorLeft = r.Role is null,
            text = r.Text,
            language = r.Language,
            translation = r.Language == readerLanguage ? null : r.Translation,
            createdAt = r.CreatedAt,
        }));
    }
}

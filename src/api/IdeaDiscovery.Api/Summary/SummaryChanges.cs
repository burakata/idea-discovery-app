using IdeaDiscovery.Api.Conversations;
using IdeaDiscovery.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IdeaDiscovery.Api.Summary;

// The one place that adds a statement and edits one, for Burak's own add and edit and for
// approving one of the Lead's proposals. Nothing here saves: the caller adds its audit row
// and saves in its own transaction. Callers check the project first and pass only its ids.
internal static class SummaryChanges
{
    public sealed record Outcome(IResult? Refusal, bool Changed);

    // What an edit may change; null leaves it as it is.
    public sealed record EditRequest(
        SummaryGroup? Group, SummarySource? Source, Dictionary<string, string> Texts, List<Guid>? Speakers);

    // Stages a new statement (version 1, never confirmed) with its first wording and speakers.
    public static Guid StageAdd(
        AppDbContext db, Guid projectId, Guid? conversationId, SummaryGroup group, SummarySource source,
        Dictionary<string, string> texts, List<Guid> speakers, Guid actor, DateTime now)
    {
        var id = Guid.NewGuid();
        var statement = new SummaryStatement
        {
            Id = id, ProjectId = projectId, ConversationId = conversationId, Group = group, Source = source,
            Version = 1, CreatedById = actor, CreatedAt = now, UpdatedAt = now,
        };
        var version = new SummaryStatementVersion
        {
            Id = Guid.NewGuid(), StatementId = id, Version = 1, ChangedById = actor, ChangedAt = now,
            ConversationId = conversationId,
        };
        foreach (var (language, text) in texts)
        {
            statement.SetText(language, text);
            version.SetText(language, text);
        }
        db.SummaryStatements.Add(statement);
        db.SummaryStatementVersions.Add(version);
        db.SummaryStatementSpeakers.AddRange(speakers.Select(u => new SummaryStatementSpeaker { StatementId = id, UserId = u }));
        return id;
    }

    // Applies an edit to a tracked statement of this project. A new wording makes a new version
    // (linked to `conversationId`); Confirmed stays Confirmed and nothing is moved to Confirmed.
    public static async Task<Outcome> ApplyEditAsync(
        AppDbContext db, SummaryStatement s, Guid? conversationId, Guid actor, DateTime now, EditRequest edit)
    {
        if (edit.Group is { } g && (g == SummaryGroup.Confirmed || s.Group == SummaryGroup.Confirmed))
            return new Outcome(SummaryEndpoints.Conflict("cannot_change_group"), false);

        var changed = false;
        if (edit.Group is { } newGroup && newGroup != s.Group) { s.Group = newGroup; changed = true; }
        if (edit.Source is { } newSource && newSource != s.Source) { s.Source = newSource; changed = true; }
        if (Languages.All.Any(l => s.Text(l) != edit.Texts[l]))
        {
            s.Version++;
            var version = new SummaryStatementVersion
            {
                Id = Guid.NewGuid(), StatementId = s.Id, Version = s.Version, ChangedById = actor,
                ChangedAt = now, ConversationId = conversationId,
            };
            foreach (var (language, text) in edit.Texts)
            {
                s.SetText(language, text);
                version.SetText(language, text);
            }
            db.SummaryStatementVersions.Add(version);
            changed = true;
            // Burak's edit of a confirmed statement is his confirmation of the new wording.
            if (s.Group == SummaryGroup.Confirmed) { s.ConfirmedById = actor; s.ConfirmedAt = now; }
        }
        if (edit.Speakers is { } speakers)
        {
            var current = await db.SummaryStatementSpeakers.Where(x => x.StatementId == s.Id).ToListAsync();
            var gone = current.Where(x => !speakers.Contains(x.UserId)).ToList();
            var added = speakers.Where(u => current.All(x => x.UserId != u)).ToList();
            // Only a newly named person must be an owner now; one who has since left may stay named.
            if (!await AllOwnersOf(db, s.ProjectId, added)) return new Outcome(SummaryEndpoints.Invalid("unknown_speaker"), false);
            db.SummaryStatementSpeakers.RemoveRange(gone);
            db.SummaryStatementSpeakers.AddRange(added.Select(u => new SummaryStatementSpeaker { StatementId = s.Id, UserId = u }));
            changed |= gone.Count > 0 || added.Count > 0;
        }
        if (changed) s.UpdatedAt = now;
        return new Outcome(null, changed);
    }

    public sealed record ConversationRef(Guid Id, int Number);

    // The active conversation, else the project's latest by number, else none.
    public static Task<ConversationRef?> CurrentConversation(AppDbContext db, Guid projectId) =>
        db.Conversations.AsNoTracking().Where(c => c.ProjectId == projectId)
            .OrderBy(c => c.State == ConversationState.Active ? 0 : 1).ThenByDescending(c => c.Number)
            .Select(c => new ConversationRef(c.Id, c.Number)).FirstOrDefaultAsync();

    // Every one of them is an owner of this project now.
    public static async Task<bool> AllOwnersOf(AppDbContext db, Guid projectId, List<Guid> userIds) =>
        userIds.Count == 0 || await db.ProjectMembers.CountAsync(
            m => m.ProjectId == projectId && m.Role == MemberRole.Owner && userIds.Contains(m.UserId)) == userIds.Count;

    // One cleaned text for every language, or null with the error code.
    public static Dictionary<string, string>? CleanTexts(Dictionary<string, string?>? raw, out string? error)
    {
        var texts = new Dictionary<string, string>();
        error = null;
        foreach (var language in Languages.All)
        {
            string? value = null;
            raw?.TryGetValue(language, out value);
            var clean = ConversationEndpoints.Clean(value, SummaryEndpoints.MaxTextLength);
            if (clean is null)
            {
                error = value?.Trim().Length > SummaryEndpoints.MaxTextLength ? "text_too_long" : "text_required";
                return null;
            }
            texts[language] = clean;
        }
        return texts;
    }
}

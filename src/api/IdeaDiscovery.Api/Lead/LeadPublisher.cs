using IdeaDiscovery.Api.Auth;
using IdeaDiscovery.Api.Data;
using Microsoft.EntityFrameworkCore;
using static IdeaDiscovery.Api.Data.SqliteRetry;

namespace IdeaDiscovery.Api.Lead;

// How a draft becomes a message that owners read. The only place that does it, for
// Burak's approval and for the automatic post alike.
public sealed record PublishRequest(
    LeadDraft Draft, string Text, LeadDraftState From, LeadDraftState To,
    string AuditAction, Func<Guid, string> AuditDetails, string? Ip,
    // Burak's id for an approval; null for an automatic post.
    Guid? ActorId,
    // Set only for an automatic post: the last message sequence the model read. The post
    // happens only if the conversation is still Automatic and nothing newer was written.
    int? AutomaticSeen = null,
    // The options offered with the question (2 to 5, already checked); null for a plain message.
    List<Dictionary<string, string>>? Options = null);

public static class LeadPublisher
{
    // Moves the draft From -> To, inserts the assistant's message, records its id on the
    // draft and writes the audit row, in one transaction. Returns the message id, or null
    // when nothing was published: the draft was no longer in From, the conversation was
    // not Active (nor, for an automatic post, still Automatic and unchanged), or the text
    // holds the no-reply token. Only the conditional update decides, so of two parallel
    // approvals, an approval and an automatic post, or a post and a mode change or finish,
    // exactly one wins.
    public static async Task<Guid?> PublishAsync(AppDbContext db, TimeProvider clock, PublishRequest request)
    {
        var text = request.Text;
        if (LeadOutput.IsNoReply(text) || LeadOutput.HasConsult(text)) return null;

        var draft = request.Draft;
        var from = request.From;
        var to = request.To;
        var automatic = request.AutomaticSeen is not null;
        var seen = request.AutomaticSeen ?? 0;
        var actor = request.ActorId;
        var now = clock.GetUtcNow().UtcDateTime;
        var decidedAt = actor is null ? (DateTime?)null : now;
        var original = automatic ? text : null;
        var messageId = Guid.NewGuid();
        var language = draft.Language;
        var assistant = MessageAuthorKind.Assistant.ToString();
        var options = request.Options;
        var optionsJson = LeadOptions.ToJson(options);

        var published = await Retrying(async () =>
        {
            db.ChangeTracker.Clear(); // a retry must not add the audit row twice
            await using var tx = await db.Database.BeginTransactionAsync();
            var changed = await db.LeadDrafts
                .Where(d => d.Id == draft.Id && d.ProjectId == draft.ProjectId && d.State == from
                    && db.Conversations.Any(c => c.Id == d.ConversationId && c.ProjectId == d.ProjectId
                        && c.State == ConversationState.Active
                        && (!automatic || (c.AiMode == AiMode.Automatic && d.Mode == AiMode.Automatic)))
                    && (!automatic || !db.Messages.Any(m => m.ConversationId == d.ConversationId && m.Sequence > seen)))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(d => d.State, to)
                    .SetProperty(d => d.Text, text)
                    .SetProperty(d => d.OriginalText, d => original ?? d.OriginalText)
                    .SetProperty(d => d.OptionsJson, optionsJson)
                    .SetProperty(d => d.SeenSequence, d => automatic ? seen : d.SeenSequence)
                    .SetProperty(d => d.FailureReason, d => automatic ? null : d.FailureReason)
                    .SetProperty(d => d.DecidedById, (Guid?)actor)
                    .SetProperty(d => d.DecidedAt, decidedAt)
                    .SetProperty(d => d.UpdatedAt, now));
            if (changed == 0) return false;

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "Messages" ("Id", "ConversationId", "AuthorKind", "AuthorId", "Text", "Language", "CreatedAt", "Sequence")
                SELECT {messageId}, c."Id", {assistant}, NULL, {text}, {language}, {now},
                       COALESCE((SELECT MAX(m."Sequence") FROM "Messages" m WHERE m."ConversationId" = c."Id"), 0) + 1
                FROM "Conversations" c
                WHERE c."Id" = {draft.ConversationId} AND c."ProjectId" = {draft.ProjectId}
                """);
            await db.LeadDrafts.Where(d => d.Id == draft.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.PublishedMessageId, (Guid?)messageId));
            if (options is not null) AddQuestion(db, draft, messageId, options, now);
            AuditLog.Add(db, clock, request.AuditAction, actor, request.Ip, draft.ProjectId, request.AuditDetails(messageId));
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return true;
        });
        return published ? messageId : null;
    }

    // The question and its options, written with the message: the given ones in order, then
    // "Something else" and "Not decided", which the app always adds.
    private static void AddQuestion(
        AppDbContext db, LeadDraft draft, Guid messageId, List<Dictionary<string, string>> options, DateTime now)
    {
        var question = new Question
        {
            Id = Guid.NewGuid(), ProjectId = draft.ProjectId, ConversationId = draft.ConversationId,
            MessageId = messageId, CreatedAt = now,
        };
        db.Questions.Add(question);
        var position = 0;
        foreach (var option in options)
        {
            var given = new QuestionOption
                { Id = Guid.NewGuid(), QuestionId = question.Id, Position = position++, Kind = QuestionOptionKind.Given };
            foreach (var (code, text) in option) given.SetText(code, text);
            db.QuestionOptions.Add(given);
        }
        foreach (var kind in new[] { QuestionOptionKind.SomethingElse, QuestionOptionKind.NotDecided })
            db.QuestionOptions.Add(new QuestionOption
                { Id = Guid.NewGuid(), QuestionId = question.Id, Position = position++, Kind = kind });
    }
}

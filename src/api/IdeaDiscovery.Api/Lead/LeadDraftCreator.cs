using IdeaDiscovery.Api.Data;
using Microsoft.EntityFrameworkCore;
using static IdeaDiscovery.Api.Data.SqliteRetry;

namespace IdeaDiscovery.Api.Lead;

public enum CreateKind { Created, DraftOpen, NotConfigured, ConversationNotActive, AiOff }

public sealed record CreateResult(CreateKind Kind, LeadDraft? Draft = null);

// The one place that makes a draft request: for an owner's message, when Burak asks
// the Lead, and for a redraft. It stores a Queued row (or a Failed one past a cap)
// and never calls the model; the worker does that. A channel only wakes the worker.
public sealed class LeadDraftCreator(AiSettings ai, LeadPrompt prompt, TimeProvider clock, ILogger<LeadDraftCreator> log)
{
    public const string CapReached = "cap_reached";

    private readonly WakeSignal _signal = new();

    public bool Enabled => ai.Provider != AiProvider.None;

    // Call after the draft row is committed.
    public void Wake() => _signal.Wake();

    // Waits for a wake-up or the poll interval (real time, whatever the app's clock says).
    public Task WaitAsync(TimeSpan poll, CancellationToken stop) => _signal.WaitAsync(poll, stop);

    // After a person's message was stored and answered: an owner's message calls the Lead,
    // and so does any message that mentions it (Burak's included); Burak's others do not.
    // Never throws and never changes that answer: if this fails, the message stands and
    // Burak can ask the Lead.
    public async Task AfterMessageAsync(
        AppDbContext db, Guid projectId, int conversationNumber, Guid messageId, string text, bool fromConsultant)
    {
        if (!Enabled) return;
        var mention = LeadMention.Calls(text);
        if (fromConsultant && !mention) return;
        var trigger = mention ? LeadDraftTrigger.Mention : LeadDraftTrigger.OwnerMessage;
        try
        {
            var conversationId = await db.Conversations.AsNoTracking()
                .Where(c => c.ProjectId == projectId && c.Number == conversationNumber)
                .Select(c => c.Id).SingleAsync();
            var result = await Retrying(() => CreateAsync(
                db, projectId, conversationId, trigger, messageId, null));
            if (result.Kind == CreateKind.Created && result.Draft!.State == LeadDraftState.Queued) Wake();
        }
        catch (Exception ex)
        {
            // The type only: the message could hold anything a person wrote.
            log.LogWarning("Could not create the Lead's draft for a message ({Error}).", ex.GetType().Name);
        }
    }

    // Saves a new draft for the conversation, unless one is open, the provider is
    // not set, the conversation is not Active or its AI mode is Off. Past a cap the draft is stored
    // Failed. Whoever calls this wakes the worker once their change is committed.
    public async Task<CreateResult> CreateAsync(
        AppDbContext db, Guid projectId, Guid conversationId,
        LeadDraftTrigger trigger, Guid? answersMessageId, Guid? requestedById, string? command = null,
        Action<LeadDraft>? alsoSave = null)
    {
        if (!Enabled) return new CreateResult(CreateKind.NotConfigured);
        db.ChangeTracker.Clear(); // a retry must not add the draft twice

        var mode = await db.Conversations.AsNoTracking()
            .Where(c => c.Id == conversationId && c.ProjectId == projectId && c.State == ConversationState.Active)
            .Select(c => (AiMode?)c.AiMode).SingleOrDefaultAsync();
        if (mode is null) return new CreateResult(CreateKind.ConversationNotActive);
        if (mode == AiMode.Off) return new CreateResult(CreateKind.AiOff);
        if (await db.LeadDrafts.AnyAsync(d => d.ConversationId == conversationId
                && (d.State == LeadDraftState.Queued || d.State == LeadDraftState.Drafting || d.State == LeadDraftState.Ready)))
            return new CreateResult(CreateKind.DraftOpen);

        var now = clock.GetUtcNow().UtcDateTime;
        var capped = await IsCappedAsync(db, projectId, now);
        Guid? limitedPerson = null;
        if (!capped && requestedById is null && answersMessageId is { } answered)
        {
            limitedPerson = await OverPersonLimitAsync(db, projectId, answered, now);
            capped = limitedPerson is not null;
        }

        var draft = new LeadDraft
        {
            Id = Guid.NewGuid(),
            ProjectId = projectId,
            ConversationId = conversationId,
            State = capped ? LeadDraftState.Failed : LeadDraftState.Queued,
            Trigger = trigger,
            Mode = mode.Value,
            AnswersMessageId = answersMessageId,
            RequestedById = requestedById,
            Command = command,
            PromptVersion = prompt.Version,
            Language = await LanguageFor(db, projectId, conversationId, answersMessageId),
            FailureReason = capped ? CapReached : null,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.LeadDrafts.Add(draft);
        alsoSave?.Invoke(draft); // saved in the same call, so the draft never exists without it
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            // A parallel request opened one first: the unique index allows one.
            db.ChangeTracker.Clear();
            return new CreateResult(CreateKind.DraftOpen);
        }
        // No model call was made: the line says which cap stopped it (error), and for whom when it was a person.
        if (capped)
            log.AiCall(LogLevel.Warning, OpsLog.LeadDraft, OpsLog.CapReached, projectId, conversationId, draft.Id, ai.Model, 0,
                limitedPerson is null ? "project_cap" : "person_cap", null);
        return new CreateResult(CreateKind.Created, draft);
    }

    // The per-person limits. The hourly one is counted within this project (like the project cap).
    // The daily one is deliberately counted across all projects: it protects the app-wide daily
    // pool, which every project shares. Only an owner is limited: Burak's messages and his own
    // asks and redrafts (requestedById is set) are not. Returns the person when the draft for
    // their message is over either limit. Drafts refused for a cap do not count.
    private async Task<Guid?> OverPersonLimitAsync(AppDbContext db, Guid projectId, Guid messageId, DateTime now)
    {
        var author = await db.Messages.AsNoTracking()
            .Where(m => m.Id == messageId).Select(m => m.AuthorId).SingleOrDefaultAsync();
        if (author is not { } person) return null;
        var isOwner = await db.ProjectMembers.AsNoTracking()
            .AnyAsync(pm => pm.ProjectId == projectId && pm.UserId == person && pm.Role == MemberRole.Owner);
        if (!isOwner) return null;

        var hourAgo = now.AddHours(-1);
        var dayAgo = now.AddDays(-1);
        var theirs =
            from d in db.LeadDrafts.AsNoTracking()
            join m in db.Messages.AsNoTracking() on d.AnswersMessageId equals (Guid?)m.Id
            where d.RequestedById == null
                && (d.FailureReason != CapReached || d.FailureReason == null)
                && (d.Trigger == LeadDraftTrigger.OwnerMessage || d.Trigger == LeadDraftTrigger.Mention)
                && m.AuthorId == person
            select new { d.ProjectId, d.CreatedAt };
        var count = await theirs.CountAsync(d => d.ProjectId == projectId && d.CreatedAt >= hourAgo);
        if (count >= ai.MaxLeadCallsPerPersonPerHour) return person;
        // Across projects on purpose: no ProjectId filter.
        var today = await theirs.CountAsync(d => d.CreatedAt >= dayAgo);
        return today >= ai.MaxLeadCallsPerPersonPerDay ? person : null;
    }

    // The model-call caps: chat drafts, summary runs and specialist runs count together, and those
    // refused for a cap do not count.
    public async Task<bool> IsCappedAsync(AppDbContext db, Guid projectId, DateTime now)
    {
        var drafts = db.LeadDrafts.AsNoTracking().Where(d => d.FailureReason != CapReached || d.FailureReason == null);
        var runs = db.SummaryProposalRuns.AsNoTracking().Where(r => r.FailureReason != CapReached || r.FailureReason == null);
        var agents = db.AgentRuns.AsNoTracking().Where(r => r.FailureReason != CapReached || r.FailureReason == null);
        var hourAgo = now.AddHours(-1);
        var dayAgo = now.AddDays(-1);
        var lastHour = await drafts.CountAsync(d => d.ProjectId == projectId && d.CreatedAt >= hourAgo)
            + await runs.CountAsync(r => r.ProjectId == projectId && r.CreatedAt >= hourAgo)
            + await agents.CountAsync(r => r.ProjectId == projectId && r.CreatedAt >= hourAgo);
        var lastDay = await drafts.CountAsync(d => d.CreatedAt >= dayAgo)
            + await runs.CountAsync(r => r.CreatedAt >= dayAgo)
            + await agents.CountAsync(r => r.CreatedAt >= dayAgo);
        return lastHour >= ai.MaxDraftsPerProjectPerHour || lastDay >= ai.MaxDraftsPerDay;
    }

    // Finishing a conversation closes its open drafts, in the same transaction as the finish.
    public static Task<int> CloseOpenAsync(AppDbContext db, Guid projectId, Guid conversationId, DateTime now) =>
        db.LeadDrafts
            .Where(d => d.ProjectId == projectId && d.ConversationId == conversationId
                && (d.State == LeadDraftState.Queued || d.State == LeadDraftState.Drafting || d.State == LeadDraftState.Ready))
            .ExecuteUpdateAsync(s => s
                .SetProperty(d => d.State, LeadDraftState.Closed)
                .SetProperty(d => d.UpdatedAt, now));

    // The language of the owner message it answers; when Burak asks, of the latest
    // owner message (the default language if there is none).
    internal static async Task<string> LanguageFor(AppDbContext db, Guid projectId, Guid conversationId, Guid? answersMessageId)
    {
        string? language;
        if (answersMessageId is { } id)
            language = await db.Messages.AsNoTracking()
                .Where(m => m.Id == id && m.ConversationId == conversationId)
                .Select(m => m.Language).SingleOrDefaultAsync();
        else
            language = await (
                from m in db.Messages.AsNoTracking()
                join pm in db.ProjectMembers on m.AuthorId equals (Guid?)pm.UserId
                where m.ConversationId == conversationId && pm.ProjectId == projectId && pm.Role == MemberRole.Owner
                orderby m.Sequence descending
                select m.Language).FirstOrDefaultAsync();
        return Languages.Resolve(language);
    }
}

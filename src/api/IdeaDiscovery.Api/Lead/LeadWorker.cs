using IdeaDiscovery.Api.Conversations;
using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Specialists;
using IdeaDiscovery.Api.Summary;
using IdeaDiscovery.Api.Translations;
using Microsoft.EntityFrameworkCore;
using static IdeaDiscovery.Api.Data.SqliteRetry;

namespace IdeaDiscovery.Api.Lead;

// Writes the Lead's drafts, one at a time. It reads Queued rows from the database
// (the creator's channel only wakes it, and a poll is the fallback), claims one by
// Queued to Drafting, builds the context from the database at that moment, asks
// the model within the timeout, and stores the result. Nothing here can change or
// lose a person's message. A draft reaches owners only through LeadPublisher: by
// Burak's approval, or here when it was written in Automatic mode and nothing
// changed meanwhile. Logs say what happened, never what was in it.
//
// The same worker also writes summary suggestions (the SummaryProposalRun rows, see
// LeadWorker.SummaryRuns.cs) and the private specialists' runs (the AgentRun rows, see
// LeadWorker.AgentRuns.cs): one queue, oldest request first, one model call at a time.
public sealed partial class LeadWorker(
    IServiceScopeFactory scopes, ILeadModel model, AiSettings ai, LeadPrompt prompt, SummaryPrompt summaryPrompt,
    SpecialistPrompts specialistPrompts, FacilitatorPrompts facilitatorPrompts, ConsultPrompts consultPrompts, LeadDraftCreator creator, TranslationQueue translations, TimeProvider clock, ILogger<LeadWorker> log) : BackgroundService
{
    // Real time, so it works whatever the app's clock says.
    public static readonly TimeSpan PollEvery = TimeSpan.FromSeconds(3);

    public const string NoReplyToken = LeadOutput.NoReplyToken;

    protected override Task ExecuteAsync(CancellationToken stop) =>
        OpsLog.RunWorkerAsync(log, nameof(LeadWorker), () => RunAsync(stop));

    private async Task RunAsync(CancellationToken stop)
    {
        await RequeueInterruptedAsync();
        while (!stop.IsCancellationRequested)
        {
            try
            {
                if (await ProcessOneAsync(stop)) continue;
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                log.LogWarning("The Lead's worker hit a problem ({Error}).", ex.GetType().Name);
            }
            try { await creator.WaitAsync(PollEvery, stop); }
            catch (OperationCanceledException) { break; }
        }
    }

    // A draft left Drafting by a restart goes back to the queue.
    private async Task RequeueInterruptedAsync()
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = clock.GetUtcNow().UtcDateTime;
            var count = await Retrying(() => db.LeadDrafts.Where(d => d.State == LeadDraftState.Drafting)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.State, LeadDraftState.Queued).SetProperty(d => d.UpdatedAt, now)));
            if (count > 0) log.LogInformation("Put {Count} interrupted Lead drafts back in the queue.", count);
            var runs = await Retrying(() => db.SummaryProposalRuns.Where(r => r.State == SummaryProposalRunState.Drafting)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.State, SummaryProposalRunState.Queued).SetProperty(r => r.UpdatedAt, now)));
            if (runs > 0) log.LogInformation("Put {Count} interrupted summary runs back in the queue.", runs);
            var agentRuns = await Retrying(() => db.AgentRuns.Where(r => r.State == AgentRunState.Drafting)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.State, AgentRunState.Queued).SetProperty(r => r.UpdatedAt, now)));
            if (agentRuns > 0) log.LogInformation("Put {Count} interrupted specialist runs back in the queue.", agentRuns);
        }
        catch (Exception ex)
        {
            log.LogWarning("Could not requeue interrupted Lead drafts ({Error}).", ex.GetType().Name);
        }
    }

    // True when it handled a draft, so the loop looks for the next one at once.
    private async Task<bool> ProcessOneAsync(CancellationToken stop)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var oldestDraft = await db.LeadDrafts.AsNoTracking().Where(d => d.State == LeadDraftState.Queued)
            .OrderBy(d => d.CreatedAt).ThenBy(d => d.Id).Select(d => new { d.Id, d.CreatedAt }).FirstOrDefaultAsync(stop);
        var oldestRun = await db.SummaryProposalRuns.AsNoTracking().Where(r => r.State == SummaryProposalRunState.Queued)
            .OrderBy(r => r.CreatedAt).ThenBy(r => r.Id).Select(r => new { r.Id, r.CreatedAt }).FirstOrDefaultAsync(stop);
        var oldestAgent = await db.AgentRuns.AsNoTracking().Where(r => r.State == AgentRunState.Queued)
            .OrderBy(r => r.CreatedAt).ThenBy(r => r.Id).Select(r => new { r.Id, r.CreatedAt }).FirstOrDefaultAsync(stop);
        if (oldestDraft is null && oldestRun is null && oldestAgent is null) return false;
        // Whichever was asked first goes first.
        if (oldestAgent is not null && (oldestDraft is null || oldestAgent.CreatedAt < oldestDraft.CreatedAt)
            && (oldestRun is null || oldestAgent.CreatedAt < oldestRun.CreatedAt))
            return await ProcessAgentRunAsync(db, oldestAgent.Id, stop);
        if (oldestRun is not null && (oldestDraft is null || oldestRun.CreatedAt < oldestDraft.CreatedAt))
            return await ProcessRunAsync(db, oldestRun.Id, stop);
        var id = oldestDraft!.Id;

        var now = clock.GetUtcNow().UtcDateTime;
        var version = prompt.Version;
        var claimed = await Retrying(() => db.LeadDrafts.Where(d => d.Id == id && d.State == LeadDraftState.Queued)
            .ExecuteUpdateAsync(s => s
                .SetProperty(d => d.State, LeadDraftState.Drafting)
                .SetProperty(d => d.Attempts, d => d.Attempts + 1)
                .SetProperty(d => d.PromptVersion, version)
                .SetProperty(d => d.UpdatedAt, now)));
        if (claimed == 0) return true;

        try
        {
            await DraftAsync(db, id, stop);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            throw; // stopping: the draft stays Drafting and is requeued at the next start
        }
        catch (Exception ex)
        {
            log.LogWarning("Lead draft {DraftId} failed unexpectedly ({Error}).", id, ex.GetType().Name);
            try { await StoreAsync(db, id, LeadDraftState.Failed, null, "error", 0); }
            catch (Exception inner)
            {
                log.LogWarning("Lead draft {DraftId} could not be marked failed ({Error}).", id, inner.GetType().Name);
            }
        }
        return true;
    }

    private async Task DraftAsync(AppDbContext db, Guid id, CancellationToken stop)
    {
        var draft = await db.LeadDrafts.AsNoTracking().SingleAsync(d => d.Id == id, stop);

        var active = await db.Conversations.AsNoTracking().AnyAsync(c =>
            c.Id == draft.ConversationId && c.ProjectId == draft.ProjectId && c.State == ConversationState.Active, stop);
        if (!active)
        {
            await StoreAsync(db, id, LeadDraftState.Closed, null, null, draft.SeenSequence);
            return;
        }

        // The translation worker may have corrected the message's language since the draft was made:
        // answer in the language it has now, and let the draft say so.
        var language = await LeadDraftCreator.LanguageFor(db, draft.ProjectId, draft.ConversationId, draft.AnswersMessageId);
        if (language != draft.Language)
        {
            await Retrying(() => db.LeadDrafts
                .Where(d => d.Id == id && d.ProjectId == draft.ProjectId && d.State == LeadDraftState.Drafting)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.Language, language), stop));
            draft.Language = language;
        }

        var facilitator = new List<string>();
        if (draft.Command is { } command) facilitator.Add(facilitatorPrompts.Block(command));
        if (await db.Conversations.AsNoTracking().AnyAsync(c =>
                c.Id == draft.ConversationId && c.ProjectId == draft.ProjectId && c.StayHighLevel, stop))
            facilitator.Add(facilitatorPrompts.Block(FacilitatorPrompts.StayHighLevel));
        // The private consult is offered only with Burak's switch on and the conversation in Review now.
        var consultable = await CanConsultAsync(db, draft);
        Task<LeadContext.Built?> Build(IReadOnlyList<string> blocks) =>
            LeadContext.BuildAsync(db, draft.ProjectId, draft.ConversationId, language, stop,
                draft.Trigger == LeadDraftTrigger.Mention ? draft.AnswersMessageId : null, blocks,
                requiresReview: !IsAutomaticEligible(draft));
        var built = await Build(consultable ? [.. facilitator, consultPrompts.Offer()] : facilitator);
        if (built is null)
        {
            await StoreAsync(db, id, LeadDraftState.Failed, null, "error", draft.SeenSequence);
            return;
        }

        // Which instructions this draft was written under.
        var instructionsVersion = built.InstructionsVersion;
        await Retrying(() => db.LeadDrafts
            .Where(d => d.Id == id && d.ProjectId == draft.ProjectId && d.State == LeadDraftState.Drafting)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.InstructionsVersion, instructionsVersion), stop));
        // A facilitator instruction shaped this draft: record the wording of that file too.
        // The consult offer shaped it too. Together the three must fit the column's 32 characters, so the
        // consult file's part is its first 6 characters (12 + 1 + 12 + 1 + 6).
        if (facilitator.Count > 0 || consultable)
        {
            var withFacilitator = prompt.Version
                + (facilitator.Count > 0 ? $"+{facilitatorPrompts.Version}" : "")
                + (consultable ? $"+{consultPrompts.Version[..6]}" : "");
            await Retrying(() => db.LeadDrafts
                .Where(d => d.Id == id && d.ProjectId == draft.ProjectId && d.State == LeadDraftState.Drafting)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.PromptVersion, withFacilitator), stop));
        }

        var call = await CallModelAsync(new LeadModelRequest(prompt.Text, built.Text, language), stop);
        void Logged(string outcome, string? error) =>
            LogCall(OpsLog.LeadDraft, outcome, draft.ProjectId, draft.ConversationId, id, call, error);

        // The Lead asked to consult (its whole output is the marker): run the specialist, then ask the
        // Lead again, once, with the answer as private background. If the run cannot start, ask again
        // without it. Either way the second request offers no consult.
        if (consultable && call.Failure is null && LeadOutput.ParseConsult(call.Output!) is var (role, reason))
        {
            Logged(OpsLog.Ok, null);
            var result = await ConsultAsync(db, draft, role, reason, stop);
            built = await Build(result is null ? facilitator : [.. facilitator, result]);
            if (built is null)
            {
                await StoreAsync(db, id, LeadDraftState.Failed, null, "error", draft.SeenSequence);
                return;
            }
            call = await CallModelAsync(new LeadModelRequest(prompt.Text, built.Text, language), stop);
        }
        var (output, failure) = (call.Output, call.Failure);

        Task Finish(LeadDraftState state, string? reason = null, string? text = null,
            List<Dictionary<string, string>>? options = null) =>
            FinishDraftAsync(db, draft, built.LastSequence, state, text, reason, options);

        if (failure is not null)
        {
            Logged(OpsLog.Failed, failure);
            await Finish(LeadDraftState.Failed, failure);
        }
        else if (LeadOutput.IsNoReply(output!))
        {
            Logged(OpsLog.NoReply, null);
            await Finish(LeadDraftState.NoReply);
        }
        else if (LeadOutput.HasConsult(output!))
        {
            // Never a message: no consult was offered, or this is the second marker.
            Logged(OpsLog.Failed, "invalid_output");
            await Finish(LeadDraftState.Failed, "invalid_output");
        }
        else if (LeadOptions.Split(output!) is var (body, options) && ConversationEndpoints.Clean(body) is { } text)
        {
            Logged(OpsLog.Ok, null);
            if (!await TryPublishAutomaticallyAsync(db, draft, text, options, built.LastSequence))
                await Finish(LeadDraftState.Ready, text: text, options: options);
        }
        else
        {
            Logged(OpsLog.Failed, "invalid_output");
            await Finish(LeadDraftState.Failed, "invalid_output");
        }
    }

    // Offered only when Burak's project switch is on and the conversation is Active and in Review.
    private static Task<bool> CanConsultAsync(AppDbContext db, LeadDraft draft) =>
        db.Conversations.AsNoTracking().AnyAsync(c =>
            c.Id == draft.ConversationId && c.ProjectId == draft.ProjectId && c.State == ConversationState.Active
            && draft.Mode == AiMode.Review && c.AiMode == AiMode.Review && db.Projects.Any(p => p.Id == c.ProjectId && p.LeadMayConsult));

    // Runs the specialist the Lead asked for, here and now, as a run of the Lead's own (trigger Lead,
    // linked to the draft, counted in the caps, reading what a run of Burak's reads). Returns the
    // private result block, or null when the run could not start or did not finish: the draft goes on
    // without it and is never lost.
    private async Task<string?> ConsultAsync(AppDbContext db, LeadDraft draft, AgentRole role, string reason, CancellationToken stop)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        AgentRun? run;
        try
        {
            run = await Retrying(async () =>
            {
                db.ChangeTracker.Clear(); // a retry must not add the run twice
                await using var tx = await db.Database.BeginTransactionAsync(stop);
                if (await db.AgentRuns.AnyAsync(r => r.ProjectId == draft.ProjectId && r.Role == role
                        && (r.State == AgentRunState.Queued || r.State == AgentRunState.Drafting), stop)
                    || await creator.IsCappedAsync(db, draft.ProjectId, now))
                    return null;
                var created = new AgentRun
                {
                    Id = Guid.CreateVersion7(), ProjectId = draft.ProjectId, ConversationId = draft.ConversationId, Role = role,
                    Trigger = AgentRunTrigger.Lead, Purpose = reason, State = AgentRunState.Queued,
                    PromptVersion = specialistPrompts.Version(role, null), CreatedAt = now, UpdatedAt = now,
                };
                db.AgentRuns.Add(created);
                await db.SaveChangesAsync(stop);
                var linked = await db.LeadDrafts
                    .Where(d => d.Id == draft.Id && d.ProjectId == draft.ProjectId && d.State == LeadDraftState.Drafting)
                    .ExecuteUpdateAsync(s => s.SetProperty(d => d.ConsultRunId, created.Id), stop);
                if (linked == 0) return null;
                await tx.CommitAsync(stop);
                draft.ConsultRunId = created.Id; // so this draft can never be posted automatically
                return created;
            });
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            return null; // another run of that role opened first
        }
        if (run is null) return null;

        await ProcessAgentRunAsync(db, run.Id, stop);
        var done = await db.AgentRuns.AsNoTracking()
            .Where(r => r.Id == run.Id && r.ProjectId == draft.ProjectId && r.State == AgentRunState.Done)
            .Select(r => r.ResultJson).SingleOrDefaultAsync(stop);
        return done is null ? null : consultPrompts.Result(SpecialistEndpoints.RoleName(role), done);
    }

    // What one model call did. Status is the provider's HTTP status when it gave one.
    private readonly record struct ModelCall(string? Output, string? Failure, int? Status, long DurationMs, string? ExceptionType = null);

    // The ai_call line: ids, model, time and a failure code, never the prompt or the reply.
    private void LogCall(string kind, string outcome, Guid projectId, Guid conversationId, Guid id, ModelCall call, string? error) =>
        log.AiCall(outcome == OpsLog.Failed ? LogLevel.Warning : LogLevel.Information, kind, outcome, projectId, conversationId,
            id, ai.Model, call.DurationMs, call.ExceptionType ?? error ?? "none", call.Status);

    // One model call within the timeout, for a draft or a summary run: the answer, or a short
    // failure code (never provider text). Stopping the app is not a failure: it throws.
    private async Task<ModelCall> CallModelAsync(LeadModelRequest request, CancellationToken stop)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(TimeSpan.FromSeconds(ai.TimeoutSeconds));
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            return new ModelCall(await model.DraftAsync(request, limit.Token), null, null, OpsLog.Since(started));
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) { return new ModelCall(null, "timeout", null, OpsLog.Since(started)); }
        catch (LeadModelException ex) { return new ModelCall(null, ex.Reason, ex.Status, OpsLog.Since(started)); }
        catch (Exception ex)
        {
            // The type only: provider messages can echo what was sent. The ai_call line carries it.
            return new ModelCall(null, "error", null, OpsLog.Since(started), ex.GetType().Name);
        }
    }

    // A chat reply written in Automatic mode, for a message (not Burak's Ask or a redraft), is
    // posted straight from Drafting if the conversation is still Active and Automatic and
    // nothing newer was written. Otherwise (false) it goes to Burak's queue as Ready.
    private async Task<bool> TryPublishAutomaticallyAsync(
        AppDbContext db, LeadDraft draft, string text, List<Dictionary<string, string>>? options, int seen)
    {
        if (!IsAutomaticEligible(draft)) return false;
        var messageId = await LeadPublisher.PublishAsync(db, clock, new PublishRequest(
            draft, text, LeadDraftState.Drafting, LeadDraftState.Published,
            "lead_auto_published", message => $"draft:{draft.Id} message:{message}", null, null, seen, options));
        if (messageId is null) return false;
        translations.Wake();
        log.LogInformation("Lead draft {DraftId} was posted automatically.", draft.Id);
        return true;
    }

    // A message arriving during the model call found a draft open. Check for it and finish
    // the old draft in one transaction, even after silence or failure. Only a new call to the
    // Lead earns another draft, through the same caps. Never retry a failure on its own.
    private async Task FinishDraftAsync(AppDbContext db, LeadDraft draft, int seen, LeadDraftState state,
        string? text, string? failure, List<Dictionary<string, string>>? options)
    {
        if (!IsAutomaticEligible(draft))
        {
            await StoreAsync(db, draft.Id, state, text, failure, seen, options);
            return;
        }
        var created = await Retrying(async () =>
        {
            db.ChangeTracker.Clear();
            await using var tx = await db.Database.BeginTransactionAsync();
            var next = await NewerCallAsync(db, draft, seen);
            var close = next is not null && state == LeadDraftState.Ready;
            var stored = await StoreAsync(db, draft.Id, close ? LeadDraftState.Closed : state,
                close ? null : text, failure, seen, close ? null : options);
            LeadDraft? replacement = null;
            if (stored && next is { } call)
            {
                var result = await creator.CreateAsync(db, draft.ProjectId, draft.ConversationId, call.Trigger, call.Answers, null);
                replacement = result.Draft;
            }
            await tx.CommitAsync();
            return replacement;
        });
        if (created?.State == LeadDraftState.Queued) creator.Wake();
    }

    private static async Task<(LeadDraftTrigger Trigger, Guid Answers)?> NewerCallAsync(
        AppDbContext db, LeadDraft draft, int seen)
    {
        var newer = await (
            from m in db.Messages.AsNoTracking()
            join pm in db.ProjectMembers.Where(x => x.ProjectId == draft.ProjectId) on m.AuthorId equals (Guid?)pm.UserId into members
            from member in members.DefaultIfEmpty()
            where m.ConversationId == draft.ConversationId && m.Sequence > seen && m.AuthorKind == MessageAuthorKind.Person
            orderby m.Sequence
            select new { m.Id, m.Text, FromOwner = member != null && member.Role == MemberRole.Owner }).ToListAsync();
        var calling = newer.Select(m => new { m.Id, Mention = LeadMention.Calls(m.Text), m.FromOwner })
            .Where(m => m.Mention || m.FromOwner).ToList();
        if (calling.Count == 0) return null;
        if (!await db.Conversations.AsNoTracking().AnyAsync(c => c.Id == draft.ConversationId
                && c.ProjectId == draft.ProjectId && c.State == ConversationState.Active && c.AiMode == AiMode.Automatic))
            return null;

        var anyMention = calling.Any(m => m.Mention);
        var trigger = anyMention ? LeadDraftTrigger.Mention : LeadDraftTrigger.OwnerMessage;
        var answers = calling.Last(m => m.Mention == anyMention).Id;
        return (trigger, answers);
    }

    public static bool IsAutomaticEligible(LeadDraft draft) =>
        draft.Mode == AiMode.Automatic && draft.ConsultRunId is null && draft.Trigger != LeadDraftTrigger.Consultant && draft.RequestedById is null;

    // Only a row that is still Drafting changes: finishing the conversation may
    // have closed it meanwhile, and that wins.
    private async Task<bool> StoreAsync(
        AppDbContext db, Guid id, LeadDraftState state, string? text, string? failure, int seen,
        List<Dictionary<string, string>>? options = null)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var optionsJson = LeadOptions.ToJson(options);
        var changed = await Retrying(() => db.LeadDrafts.Where(d => d.Id == id && d.State == LeadDraftState.Drafting)
            .ExecuteUpdateAsync(s => s
                .SetProperty(d => d.State, state)
                .SetProperty(d => d.Text, text)
                .SetProperty(d => d.OriginalText, text)
                .SetProperty(d => d.OptionsJson, optionsJson)
                .SetProperty(d => d.FailureReason, failure)
                .SetProperty(d => d.SeenSequence, seen)
                .SetProperty(d => d.UpdatedAt, now)));
        log.LogInformation("Lead draft {DraftId} finished as {State}{Stored}.", id, state, changed == 0 ? " (discarded: no longer drafting)" : "");
        return changed != 0;
    }
}

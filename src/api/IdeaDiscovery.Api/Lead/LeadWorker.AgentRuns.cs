using System.Text.Json;
using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Outputs;
using IdeaDiscovery.Api.Specialists;
using Microsoft.EntityFrameworkCore;
using static IdeaDiscovery.Api.Data.SqliteRetry;

namespace IdeaDiscovery.Api.Lead;

// The private specialists' runs (the Clarity Reviewer, the Domain Specialist and the Summary
// Editor) of the Lead's worker. A run reads Queued, is claimed Queued to Drafting, gets its context from the database at
// that moment, makes one model call within the timeout and stores the checked result. A result is
// for Burak only: nothing here posts a message or touches the summary, and what the Summary Editor
// drafts is a Draft output version that owners never read before Burak approves it. Logs say what happened,
// never what was in it.
public sealed partial class LeadWorker
{
    // True when it handled a run, so the loop looks for the next request at once.
    private async Task<bool> ProcessAgentRunAsync(AppDbContext db, Guid id, CancellationToken stop)
    {
        var role = await db.AgentRuns.AsNoTracking().Where(r => r.Id == id).Select(r => (AgentRole?)r.Role).SingleOrDefaultAsync(stop);
        if (role is null) return true;
        var now = clock.GetUtcNow().UtcDateTime;
        var version = specialistPrompts.Version(role.Value);
        var claimed = await Retrying(() => db.AgentRuns
            .Where(r => r.Id == id && r.State == AgentRunState.Queued)
            .ExecuteUpdateAsync(s => s
                .SetProperty(r => r.State, AgentRunState.Drafting)
                .SetProperty(r => r.Attempts, r => r.Attempts + 1)
                .SetProperty(r => r.PromptVersion, version)
                .SetProperty(r => r.UpdatedAt, now)));
        if (claimed == 0) return true;

        try
        {
            await RunAgentAsync(db, id, stop);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            throw; // stopping: the run stays Drafting and is requeued at the next start
        }
        catch (Exception ex)
        {
            log.LogWarning("Specialist run {RunId} failed unexpectedly ({Error}).", id, ex.GetType().Name);
            try { await FinishAgentRunAsync(db, id, AgentRunState.Failed, "error", null, null, []); }
            catch (Exception inner)
            {
                log.LogWarning("Specialist run {RunId} could not be marked failed ({Error}).", id, inner.GetType().Name);
            }
        }
        return true;
    }

    private async Task RunAgentAsync(AppDbContext db, Guid id, CancellationToken stop)
    {
        var run = await db.AgentRuns.AsNoTracking().SingleAsync(r => r.Id == id, stop);
        var task = run.Role == AgentRole.SummaryEditor ? SummaryEditorTask.Parse(run.Purpose) : null;
        // Read before the context, so a version approved during the run makes the draft stale.
        var basedOn = task is null ? 0
            : await ApprovedOutputs.LatestNumberAsync(db, run.ProjectId, task.Kind, task.Conversation, stop);
        var built = await SpecialistContext.BuildAsync(
            db, run.Role, run.ProjectId, run.ConversationId, run.Purpose, stop,
            run.Trigger == AgentRunTrigger.Consultant && run.Role == AgentRole.ClarityReviewer && run.Purpose is { } focus ? facilitatorPrompts.Block(focus) : null);
        if (built is null)
        {
            await FinishAgentRunAsync(db, id, AgentRunState.Failed, "error", null, null, []);
            return;
        }

        if (built.Text.Contains("<facilitator_instruction"))
        {
            var withFacilitator = $"{specialistPrompts.Version(run.Role)}+{facilitatorPrompts.Version}";
            await Retrying(() => db.AgentRuns
                .Where(r => r.Id == id && r.ProjectId == run.ProjectId && r.State == AgentRunState.Drafting)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.PromptVersion, withFacilitator), stop));
        }

        var call = await CallModelAsync(
            new LeadModelRequest(
                specialistPrompts.Text(run.Role), built.Text, Languages.Default,
                run.Role switch
                {
                    AgentRole.ClarityReviewer => LeadRequestKind.ClarityReview,
                    AgentRole.SummaryEditor => LeadRequestKind.SummaryEditor,
                    _ => LeadRequestKind.DomainSpecialist,
                }),
            stop);
        var (output, failure) = (call.Output, call.Failure);
        void Logged(string outcome, string? error) =>
            LogCall(OpsLog.Specialist, outcome, run.ProjectId, run.ConversationId, id, call, error);
        if (failure is not null)
        {
            Logged(OpsLog.Failed, failure);
            await FinishAgentRunAsync(db, id, AgentRunState.Failed, failure, built, null, []);
            return;
        }

        var result = SpecialistOutput.Parse(run.Role, output, built.Messages, task);
        if (!result.Valid)
        {
            Logged(OpsLog.Failed, "invalid_output");
            await FinishAgentRunAsync(db, id, AgentRunState.Failed, "invalid_output", built, null, []);
        }
        else
        {
            Logged(OpsLog.Ok, null);
            await FinishAgentRunAsync(db, id, AgentRunState.Done, null, built, result.Json, result.Cited, basedOn);
        }
    }

    // Only a run that is still Drafting changes. The result, its sources and what the run read are
    // stored in the same transaction, so a run is never Done without them.
    private async Task FinishAgentRunAsync(
        AppDbContext db, Guid id, AgentRunState state, string? failure, SpecialistContext.Built? built,
        string? resultJson, List<int> cited, int basedOn = 0)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var stored = await Retrying(async () =>
        {
            db.ChangeTracker.Clear(); // a retry must not add the sources twice
            await using var tx = await db.Database.BeginTransactionAsync();
            var run = await db.AgentRuns.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id);
            if (run is null) return false; // deleted with its project or a person while the model worked
            var changed = await db.AgentRuns.Where(r => r.Id == id && r.State == AgentRunState.Drafting)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(r => r.State, state)
                    .SetProperty(r => r.FailureReason, failure)
                    .SetProperty(r => r.ResultJson, resultJson)
                    .SetProperty(r => r.InstructionsVersion, built == null ? null : built.InstructionsVersion)
                    .SetProperty(r => r.ContextFirstSequence, built == null ? 0 : built.FirstSequence)
                    .SetProperty(r => r.SeenSequence, built == null ? 0 : built.LastSequence)
                    .SetProperty(r => r.ContextLeftOut, built == null ? 0 : built.LeftOut)
                    .SetProperty(r => r.SummaryIncluded, built != null && built.SummaryIncluded)
                    .SetProperty(r => r.UpdatedAt, now));
            if (changed == 0) return false;

            // The numbers the model cited are this conversation's sequences: find those messages.
            var messageIds = await db.Messages.AsNoTracking()
                .Where(m => m.ConversationId == run.ConversationId && cited.Contains(m.Sequence))
                .Select(m => m.Id).ToListAsync();
            db.AgentRunSources.AddRange(messageIds.Select(m => new AgentRunSource { RunId = id, MessageId = m }));
            if (state == AgentRunState.Done && run.Role == AgentRole.SummaryEditor)
                await StageOutputDraftAsync(db, run, resultJson!, basedOn, now);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return true;
        });
        log.LogInformation("Specialist run {RunId} finished as {State}{Stored}.",
            id, state, stored ? "" : " (discarded: no longer drafting)");
    }

    // The Summary Editor's draft, for Burak's review. It replaces a draft of the same output that
    // still waits. Called inside the transaction that finishes the run.
    private static async Task StageOutputDraftAsync(
        AppDbContext db, AgentRun run, string resultJson, int basedOn, DateTime now)
    {
        var task = SummaryEditorTask.Parse(run.Purpose)!;
        await db.OutputVersions
            .Where(v => v.ProjectId == run.ProjectId && v.Kind == task.Kind && v.ConversationNumber == task.Conversation
                && v.State == OutputState.Draft)
            .ExecuteUpdateAsync(s => s.SetProperty(v => v.State, OutputState.Rejected).SetProperty(v => v.DecidedAt, now));
        using var result = JsonDocument.Parse(resultJson);
        db.OutputVersions.Add(new OutputVersion
        {
            Id = Guid.NewGuid(), ProjectId = run.ProjectId, Kind = task.Kind,
            Number = await ApprovedOutputs.NextNumberAsync(db, run.ProjectId, task.Kind),
            ContentJson = result.RootElement.GetProperty("content").GetRawText(), State = OutputState.Draft,
            ConversationId = run.ConversationId, ConversationNumber = task.Conversation,
            CreatedById = run.RequestedById, CreatedAt = now, AgentRunId = run.Id, BasedOnNumber = basedOn,
        });
    }
}

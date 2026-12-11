using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Summary;
using Microsoft.EntityFrameworkCore;
using static IdeaDiscovery.Api.Data.SqliteRetry;

namespace IdeaDiscovery.Api.Lead;

// The summary suggestion runs of the Lead's worker. A run reads Queued, is claimed Queued to
// Drafting, gets its context from the database at that moment, makes one model call within the
// timeout and stores the proposals that passed the checks. It never touches a statement: a
// proposal waits for Burak. Logs say what happened, never what was in it.
public sealed partial class LeadWorker
{
    // True when it handled a run, so the loop looks for the next request at once.
    private async Task<bool> ProcessRunAsync(AppDbContext db, Guid id, CancellationToken stop)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var version = summaryPrompt.Version;
        var claimed = await Retrying(() => db.SummaryProposalRuns
            .Where(r => r.Id == id && r.State == SummaryProposalRunState.Queued)
            .ExecuteUpdateAsync(s => s
                .SetProperty(r => r.State, SummaryProposalRunState.Drafting)
                .SetProperty(r => r.Attempts, r => r.Attempts + 1)
                .SetProperty(r => r.PromptVersion, version)
                .SetProperty(r => r.UpdatedAt, now)));
        if (claimed == 0) return true;

        try
        {
            await RunAsync(db, id, stop);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            throw; // stopping: the run stays Drafting and is requeued at the next start
        }
        catch (Exception ex)
        {
            log.LogWarning("Summary run {RunId} failed unexpectedly ({Error}).", id, ex.GetType().Name);
            try { await FinishRunAsync(db, id, SummaryProposalRunState.Failed, "error", 0, []); }
            catch (Exception inner)
            {
                log.LogWarning("Summary run {RunId} could not be marked failed ({Error}).", id, inner.GetType().Name);
            }
        }
        return true;
    }

    private async Task RunAsync(AppDbContext db, Guid id, CancellationToken stop)
    {
        var run = await db.SummaryProposalRuns.AsNoTracking().SingleAsync(r => r.Id == id, stop);
        var built = await SummaryContext.BuildAsync(db, run.ProjectId, run.ConversationId, stop);
        if (built is null)
        {
            await FinishRunAsync(db, id, SummaryProposalRunState.Failed, "error", 0, []);
            return;
        }

        // Which instructions this run was written under.
        var instructionsVersion = built.InstructionsVersion;
        await Retrying(() => db.SummaryProposalRuns
            .Where(r => r.Id == id && r.ProjectId == run.ProjectId && r.State == SummaryProposalRunState.Drafting)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.InstructionsVersion, instructionsVersion), stop));

        // The prompt asks for both languages together, so no single reply language is passed.
        var call = await CallModelAsync(
            new LeadModelRequest(summaryPrompt.Text, built.Text, Languages.Default, LeadRequestKind.SummaryProposals), stop);
        var (output, failure) = (call.Output, call.Failure);
        void Logged(string outcome, string? error) =>
            LogCall(OpsLog.SummaryProposals, outcome, run.ProjectId, run.ConversationId, id, call, error);
        if (failure is not null)
        {
            Logged(OpsLog.Failed, failure);
            await FinishRunAsync(db, id, SummaryProposalRunState.Failed, failure, built.LastSequence, []);
            return;
        }

        var result = SummaryProposalOutput.Parse(output, built.Statements, built.Messages);
        if (!result.Valid)
        {
            Logged(OpsLog.Failed, "invalid_output");
            await FinishRunAsync(db, id, SummaryProposalRunState.Failed, "invalid_output", built.LastSequence, []);
        }
        else
        {
            Logged(OpsLog.Ok, null);
            await FinishRunAsync(db, id, SummaryProposalRunState.Done, null, built.LastSequence, result.Proposals);
        }
    }

    // Only a run that is still Drafting changes. The proposals are stored in the same
    // transaction, so a run is never Done without them.
    private async Task FinishRunAsync(
        AppDbContext db, Guid id, SummaryProposalRunState state, string? failure, int seen,
        List<SummaryProposalOutput.Proposal> proposals)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var stored = await Retrying(async () =>
        {
            db.ChangeTracker.Clear(); // a retry must not add the proposals twice
            await using var tx = await db.Database.BeginTransactionAsync();
            var run = await db.SummaryProposalRuns.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id);
            if (run is null) return false; // deleted with its project while the model worked
            var changed = await db.SummaryProposalRuns.Where(r => r.Id == id && r.State == SummaryProposalRunState.Drafting)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(r => r.State, state)
                    .SetProperty(r => r.FailureReason, failure)
                    .SetProperty(r => r.SeenSequence, seen)
                    .SetProperty(r => r.UpdatedAt, now));
            if (changed == 0) return false;

            // The numbers the model cited are this conversation's sequences: find those messages.
            var wanted = proposals.SelectMany(p => p.Messages).Distinct().ToList();
            var messageIds = await db.Messages.AsNoTracking()
                .Where(m => m.ConversationId == run.ConversationId && wanted.Contains(m.Sequence))
                .ToDictionaryAsync(m => m.Sequence, m => m.Id);
            for (var i = 0; i < proposals.Count; i++)
            {
                var p = proposals[i];
                var proposal = new SummaryProposal
                {
                    Id = Guid.NewGuid(), RunId = id, ProjectId = run.ProjectId, Position = i, Action = p.Action,
                    Group = p.Group, State = SummaryProposalState.Ready,
                    StatementId = p.Statement?.Id, StatementVersion = p.Statement?.Version, StatementUpdatedAt = p.Statement?.UpdatedAt, CreatedAt = now,
                };
                foreach (var (language, text) in p.Texts) proposal.SetModelText(language, text);
                db.SummaryProposals.Add(proposal);
                db.SummaryProposalSources.AddRange(p.Messages.Where(messageIds.ContainsKey)
                    .Select(n => new SummaryProposalSource { ProposalId = proposal.Id, MessageId = messageIds[n] }));
            }
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return true;
        });
        log.LogInformation("Summary run {RunId} finished as {State}{Stored} with {Count} proposals.",
            id, state, stored ? "" : " (discarded: no longer drafting)", stored ? proposals.Count : 0);
    }
}

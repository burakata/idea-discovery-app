using IdeaDiscovery.Api.Auth;
using IdeaDiscovery.Api.Conversations;
using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Lead;
using IdeaDiscovery.Api.Projects;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static IdeaDiscovery.Api.Data.SqliteRetry;
using static IdeaDiscovery.Api.Summary.SummaryEndpoints;

namespace IdeaDiscovery.Api.Summary;

// Burak's side of the Lead's summary suggestions: ask for a run, read its proposals, approve
// one (optionally edited) or reject it. Every route is under /consultant (the consultant
// policy), then ProjectAccess for the project, and every query is scoped by that project's id.
// Proposals are private: no route outside /consultant reads them, and only an approved one
// becomes a statement, through the same code as Burak's own add and edit. The AI never confirms.
public static class SummaryProposalEndpoints
{
    private sealed record ApproveRequest(Dictionary<string, string?>? Text, string? Group);

    private sealed record Approved(IResult? Refusal, Guid? StatementId);

    public static void MapSummaryProposals(this IEndpointRouteBuilder app)
    {
        var consultant = app.MapGroup("/consultant").RequireAuthorization(SessionValidation.ConsultantPolicy);

        consultant.MapPost("/projects/{projectId:guid}/summary-proposals", async (
            Guid projectId, HttpContext http, AppDbContext db, TimeProvider clock, LeadDraftCreator creator,
            SummaryPrompt prompt) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            if (!creator.Enabled) return Conflict("lead_unavailable");
            // The active conversation, else the latest.
            var conversation = await SummaryChanges.CurrentConversation(db, project.Id);
            if (conversation is null) return Conflict("no_conversation");

            var actor = SessionValidation.UserId(http.User)!.Value;
            var now = clock.GetUtcNow().UtcDateTime;
            SummaryProposalRun? run = null;
            try
            {
                run = await Retrying(async () =>
                {
                    db.ChangeTracker.Clear(); // a retry must not add the run twice
                    await using var tx = await db.Database.BeginTransactionAsync();
                    if (await db.SummaryProposalRuns.AnyAsync(r => r.ProjectId == project.Id
                            && (r.State == SummaryProposalRunState.Queued || r.State == SummaryProposalRunState.Drafting)))
                        return null;
                    var capped = await creator.IsCappedAsync(db, project.Id, now);
                    var created = new SummaryProposalRun
                    {
                        Id = Guid.NewGuid(), ProjectId = project.Id, ConversationId = conversation.Id, RequestedById = actor,
                        State = capped ? SummaryProposalRunState.Failed : SummaryProposalRunState.Queued,
                        PromptVersion = prompt.Version,
                        FailureReason = capped ? LeadDraftCreator.CapReached : null,
                        CreatedAt = now, UpdatedAt = now,
                    };
                    db.SummaryProposalRuns.Add(created);
                    // The last run's suggestions that are still waiting are replaced by this one's.
                    // A run refused for a cap writes nothing new, so it leaves them waiting.
                    if (!capped)
                        await db.SummaryProposals
                            .Where(p => p.ProjectId == project.Id && p.State == SummaryProposalState.Ready)
                            .ExecuteUpdateAsync(s => s.SetProperty(p => p.State, SummaryProposalState.Closed));
                    AuditLog.Add(db, clock, "summary_proposals_requested", actor, Ip(http), project.Id,
                        $"run:{created.Id} conversation:{conversation.Id}");
                    await db.SaveChangesAsync();
                    await tx.CommitAsync();
                    return created;
                });
            }
            catch (DbUpdateException ex) when (IsUniqueViolation(ex))
            {
                return Conflict("run_in_progress"); // a parallel ask opened one first
            }
            if (run is null) return Conflict("run_in_progress");
            if (run.State == SummaryProposalRunState.Queued) creator.Wake();
            return Results.Accepted(null, new { run = DescribeRun(run, conversation.Number) });
        }).WithMetadata(new RequestSizeLimitAttribute(ConversationEndpoints.MaxBodyBytes));

        consultant.MapGet("/projects/{projectId:guid}/summary-proposals", async (
            Guid projectId, HttpContext http, AppDbContext db) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            var run = await db.SummaryProposalRuns.AsNoTracking().Where(r => r.ProjectId == project.Id)
                .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).FirstOrDefaultAsync();
            var proposals = await db.SummaryProposals.AsNoTracking()
                .Where(p => p.ProjectId == project.Id && p.State == SummaryProposalState.Ready)
                .OrderBy(p => p.CreatedAt).ThenBy(p => p.Position).ThenBy(p => p.Id).ToListAsync();
            return Results.Ok(new
            {
                run = run is null ? null : DescribeRun(run, await NumberOf(db, project.Id, run.ConversationId)),
                proposals = await Describe(db, http, project.Id, proposals),
            });
        });

        consultant.MapPost("/projects/{projectId:guid}/summary-proposals/{proposalId:guid}/approve", async (
            Guid projectId, Guid proposalId, HttpContext http, AppDbContext db, TimeProvider clock) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            var found = await FindProposal(db, project.Id, proposalId);
            if (found is null) return Results.NotFound();

            // The body is optional; one that is there but cannot be read is never ignored.
            ApproveRequest? body;
            if (http.Request.HasJsonContentType())
            {
                try { body = await http.Request.ReadFromJsonAsync<ApproveRequest>(LeadEndpoints.ApproveOptions); }
                catch (System.Text.Json.JsonException) { return Invalid(); }
                catch (BadHttpRequestException ex) when (ex.StatusCode != StatusCodes.Status413PayloadTooLarge) { return Invalid(); }
                if (body is null || body.Text?.Keys.Any(code => !Languages.IsSupported(code)) == true) return Invalid();
            }
            else if (LeadEndpoints.HasBody(http.Request)) return Invalid();
            else body = new ApproveRequest(null, null);

            // Early or Open only: nothing the AI wrote moves to Confirmed.
            var group = found.Group;
            if (body.Group is not null)
            {
                if (!TryParse<SummaryGroup>(body.Group, out group) || group == SummaryGroup.Confirmed) return Invalid();
            }
            // What Burak sends replaces the model's wording language by language; what he leaves out stays.
            var raw = new Dictionary<string, string?>();
            foreach (var language in Languages.All)
                raw[language] = body.Text is not null && body.Text.TryGetValue(language, out var given) && given is not null
                    ? given : found.Text(language);
            var texts = SummaryChanges.CleanTexts(raw, out var textError);
            if (texts is null) return Invalid(textError!);
            if (found.State != SummaryProposalState.Ready) return Conflict("not_ready");

            var actor = SessionValidation.UserId(http.User)!.Value;
            var now = clock.GetUtcNow().UtcDateTime;
            var outcome = await Retrying(() => ApproveAsync(db, http, clock, project.Id, proposalId, group, texts, actor, now));
            if (outcome.Refusal is not null) return outcome.Refusal;
            return Results.Ok((await Read(db, http.User, project.Id, outcome.StatementId)).Single());
        }).WithMetadata(new RequestSizeLimitAttribute(ConversationEndpoints.MaxBodyBytes));

        consultant.MapPost("/projects/{projectId:guid}/summary-proposals/{proposalId:guid}/reject", async (
            Guid projectId, Guid proposalId, HttpContext http, AppDbContext db, TimeProvider clock) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            if (await FindProposal(db, project.Id, proposalId) is null) return Results.NotFound();

            var actor = SessionValidation.UserId(http.User)!.Value;
            var now = clock.GetUtcNow().UtcDateTime;
            return await Retrying(async () =>
            {
                db.ChangeTracker.Clear();
                await using var tx = await db.Database.BeginTransactionAsync();
                var changed = await db.SummaryProposals
                    .Where(p => p.Id == proposalId && p.ProjectId == project.Id && p.State == SummaryProposalState.Ready)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(p => p.State, SummaryProposalState.Rejected)
                        .SetProperty(p => p.DecidedById, (Guid?)actor)
                        .SetProperty(p => p.DecidedAt, (DateTime?)now));
                if (changed == 0) return Conflict("not_ready");
                AuditLog.Add(db, clock, "summary_proposal_rejected", actor, Ip(http), project.Id, $"proposal:{proposalId}");
                await db.SaveChangesAsync();
                await tx.CommitAsync();
                return Results.NoContent();
            });
        });
    }

    // One approval, in one transaction: the proposal's change of state, the statement through the
    // shared add or edit, its sources, and both audit rows. A refusal leaves everything as it was.
    private static async Task<Approved> ApproveAsync(
        AppDbContext db, HttpContext http, TimeProvider clock, Guid projectId, Guid proposalId,
        SummaryGroup group, Dictionary<string, string> texts, Guid actor, DateTime now)
    {
        db.ChangeTracker.Clear(); // a retry must not add the rows twice
        await using var tx = await db.Database.BeginTransactionAsync();
        // The one conditional update decides: of two parallel approvals, exactly one wins.
        var claimed = await db.SummaryProposals
            .Where(p => p.Id == proposalId && p.ProjectId == projectId && p.State == SummaryProposalState.Ready)
            .ExecuteUpdateAsync(s => s
                .SetProperty(p => p.State, SummaryProposalState.Approved)
                .SetProperty(p => p.DecidedById, (Guid?)actor)
                .SetProperty(p => p.DecidedAt, (DateTime?)now));
        if (claimed == 0) return new Approved(Conflict("not_ready"), null);

        var proposal = await db.SummaryProposals.SingleAsync(p => p.Id == proposalId && p.ProjectId == projectId);
        var run = await db.SummaryProposalRuns.AsNoTracking()
            .SingleAsync(r => r.Id == proposal.RunId && r.ProjectId == projectId);
        var messageIds = await db.SummaryProposalSources.AsNoTracking()
            .Where(x => x.ProposalId == proposalId).Select(x => x.MessageId).ToListAsync();
        // "Said by": the owners of this project now who wrote the source messages, in the run's conversation.
        var owners = await (
            from m in db.Messages.AsNoTracking()
            join pm in db.ProjectMembers.Where(x => x.ProjectId == projectId && x.Role == MemberRole.Owner)
                on m.AuthorId equals (Guid?)pm.UserId
            where messageIds.Contains(m.Id) && m.ConversationId == run.ConversationId && m.AuthorKind == MessageAuthorKind.Person
            select pm.UserId).Distinct().ToListAsync();

        foreach (var (language, text) in texts) proposal.SetText(language, text);
        proposal.Group = group;

        Guid statementId;
        bool edited = false;
        if (proposal.Action == SummaryProposalAction.Add)
        {
            statementId = SummaryChanges.StageAdd(
                db, projectId, run.ConversationId, group, SummarySource.Discussion, texts, owners, actor, now);
            db.SummaryStatementSources.AddRange(messageIds.Select(m => new SummaryStatementSource { StatementId = statementId, MessageId = m }));
            AuditLog.Add(db, clock, "summary_statement_added", actor, Ip(http), projectId, $"statement:{statementId} version:1");
        }
        else
        {
            var statement = await db.SummaryStatements
                .Where(s => s.Id == proposal.StatementId && s.ProjectId == projectId).SingleOrDefaultAsync();
            // Edited, confirmed or removed since the run read it: the proposal no longer fits.
            if (statement is null || statement.RemovedAt != null || statement.Group == SummaryGroup.Confirmed
                || statement.Version != proposal.StatementVersion || statement.UpdatedAt != proposal.StatementUpdatedAt)
                return new Approved(Conflict("statement_changed"), null);
            statementId = statement.Id;

            var speakers = await db.SummaryStatementSpeakers.Where(x => x.StatementId == statementId)
                .Select(x => x.UserId).ToListAsync();
            speakers.AddRange(owners.Where(o => !speakers.Contains(o)));
            var outcome = await SummaryChanges.ApplyEditAsync(
                db, statement, run.ConversationId, actor, now, new SummaryChanges.EditRequest(group, null, texts, speakers));
            if (outcome.Refusal is not null) return new Approved(outcome.Refusal, null);
            edited = outcome.Changed;

            var linked = await db.SummaryStatementSources.Where(x => x.StatementId == statementId)
                .Select(x => x.MessageId).ToListAsync();
            db.SummaryStatementSources.AddRange(messageIds.Where(m => !linked.Contains(m))
                .Select(m => new SummaryStatementSource { StatementId = statementId, MessageId = m }));
            if (edited)
                AuditLog.Add(db, clock, "summary_statement_edited", actor, Ip(http), projectId, $"statement:{statementId} version:{statement.Version}");
        }

        proposal.ResultStatementId = statementId;
        AuditLog.Add(db, clock, "summary_proposal_approved", actor, Ip(http), projectId, $"proposal:{proposalId} statement:{statementId}");
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new Approved(null, statementId);
    }

    private static Task<SummaryProposal?> FindProposal(AppDbContext db, Guid projectId, Guid proposalId) =>
        db.SummaryProposals.AsNoTracking().Where(p => p.Id == proposalId && p.ProjectId == projectId).SingleOrDefaultAsync();

    private static Task<int> NumberOf(AppDbContext db, Guid projectId, Guid conversationId) =>
        db.Conversations.AsNoTracking().Where(c => c.Id == conversationId && c.ProjectId == projectId)
            .Select(c => c.Number).SingleAsync();

    private static object DescribeRun(SummaryProposalRun r, int conversationNumber) => new
    {
        id = r.Id,
        state = Wire(r.State),
        failureReason = r.FailureReason,
        conversationNumber,
        createdAt = r.CreatedAt,
    };

    private static async Task<List<object>> Describe(
        AppDbContext db, HttpContext http, Guid projectId, List<SummaryProposal> proposals)
    {
        if (proposals.Count == 0) return [];
        var readerLanguage = await ConversationEndpoints.ReaderLanguage(db, http.User);
        var runIds = proposals.Select(p => p.RunId).Distinct().ToList();
        var runs = await db.SummaryProposalRuns.AsNoTracking()
            .Where(r => r.ProjectId == projectId && runIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id);
        // The newest message a person wrote in each run's conversation: newer than the run read = stale.
        var conversationIds = runs.Values.Select(r => r.ConversationId).Distinct().ToList();
        var newest = (await db.Messages.AsNoTracking()
            .Where(m => conversationIds.Contains(m.ConversationId) && m.AuthorKind == MessageAuthorKind.Person
                && db.Conversations.Any(c => c.Id == m.ConversationId && c.ProjectId == projectId))
            .GroupBy(m => m.ConversationId).Select(g => new { g.Key, Last = g.Max(m => m.Sequence) }).ToListAsync())
            .ToDictionary(x => x.Key, x => x.Last);
        var statementIds = proposals.Where(p => p.StatementId != null).Select(p => p.StatementId!.Value).Distinct().ToList();
        var statements = await db.SummaryStatements.AsNoTracking()
            .Where(s => s.ProjectId == projectId && s.RemovedAt == null && statementIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id);
        var sources = await SummarySources.ReadForProposalsAsync(
            db, projectId, proposals.Select(p => p.Id).ToList(), readerLanguage);

        Dictionary<string, string> TextOf(Func<string, string> text) => Languages.All.ToDictionary(l => l, text);

        return proposals.Select(p =>
        {
            var run = runs[p.RunId];
            var statement = p.StatementId is { } sid ? statements.GetValueOrDefault(sid) : null;
            return (object)new
            {
                id = p.Id,
                state = Wire(p.State),
                action = Wire(p.Action),
                group = Wire(p.Group),
                text = TextOf(p.Text),
                statementId = p.StatementId,
                statementText = statement is null ? null : TextOf(statement.Text),
                stale = newest.GetValueOrDefault(run.ConversationId) > run.SeenSequence,
                sources = sources.GetValueOrDefault(p.Id) ?? [],
            };
        }).ToList();
    }
}

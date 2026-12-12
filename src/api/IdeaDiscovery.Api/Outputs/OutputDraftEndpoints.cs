using System.Text.Json;
using IdeaDiscovery.Api.Auth;
using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Projects;
using IdeaDiscovery.Api.Specialists;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static IdeaDiscovery.Api.Data.SqliteRetry;
using static IdeaDiscovery.Api.Summary.SummaryEndpoints;

namespace IdeaDiscovery.Api.Outputs;

// Burak's review of the AI's drafts of the idea page and the next guide (see DraftTask): read the ones that wait, approve one (as he
// edited it) or reject it. Every route is under /consultant (the consultant policy), then
// ProjectAccess for the project, and every query is scoped by that project's id. A draft is
// private: the members' reads take Approved versions only.
public static class OutputDraftEndpoints
{
    public static void MapOutputDrafts(this IEndpointRouteBuilder app)
    {
        var consultant = app.MapGroup("/consultant").RequireAuthorization(SessionValidation.ConsultantPolicy);

        consultant.MapGet("/projects/{projectId:guid}/output-drafts", async (
            Guid projectId, HttpContext http, AppDbContext db) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            var drafts = await db.OutputVersions.AsNoTracking()
                .Where(v => v.ProjectId == project.Id && v.State == OutputState.Draft)
                .OrderByDescending(v => v.CreatedAt).ThenByDescending(v => v.Number).ToListAsync();
            return Results.Ok(new { drafts = await Describe(db, project.Id, drafts) });
        });

        // The body is the content as Burak approves it, in the shape of his own save.
        consultant.MapPost("/projects/{projectId:guid}/output-drafts/{draftId:guid}/approve", async (
            Guid projectId, Guid draftId, HttpContext http, AppDbContext db, TimeProvider clock) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            var draft = await Find(db, project.Id, draftId);
            if (draft is null) return Results.NotFound();

            var body = await OutputEndpoints.ReadBody(http);
            var content = body is { } element ? OutputContent.Normalise(draft.Kind, element) : null;
            if (content is null || !FitsDraft(draft, content)) return Results.BadRequest(new { error = "invalid_request" });

            var actor = SessionValidation.UserId(http.User)!.Value;
            var now = clock.GetUtcNow().UtcDateTime;
            return await Retrying(async () =>
            {
                db.ChangeTracker.Clear(); // a retry must not add the audit row twice
                await using var tx = await db.Database.BeginTransactionAsync();
                // A guide is for the conversation that is open now, or the one after the latest.
                if (draft.ConversationNumber is { } wanted && !await OutputEndpoints.MayGuide(db, project.Id, wanted))
                    return Conflict("conversation_not_active");
                // The version takes its place after everything saved since the draft was made.
                var number = await ApprovedOutputs.NextNumberAsync(db, project.Id, draft.Kind);
                // The one conditional update decides: of two parallel decisions, exactly one wins.
                var changed = await db.OutputVersions
                    .Where(v => v.Id == draftId && v.ProjectId == project.Id && v.State == OutputState.Draft)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(v => v.State, OutputState.Approved)
                        .SetProperty(v => v.Number, number)
                        .SetProperty(v => v.ContentJson, content)
                        .SetProperty(v => v.DecidedById, (Guid?)actor)
                        .SetProperty(v => v.DecidedAt, (DateTime?)now));
                if (changed == 0) return Conflict("not_ready");
                // Never the text.
                AuditLog.Add(db, clock, "output_draft_approved", actor, Ip(http), project.Id,
                    $"kind:{OutputContent.Slug(draft.Kind)} version:{number} run:{draft.AgentRunId}");
                await db.SaveChangesAsync();
                await tx.CommitAsync();
                return Results.NoContent();
            });
        }).WithMetadata(new RequestSizeLimitAttribute(OutputEndpoints.OutputBodyBytes));

        consultant.MapPost("/projects/{projectId:guid}/output-drafts/{draftId:guid}/reject", async (
            Guid projectId, Guid draftId, HttpContext http, AppDbContext db, TimeProvider clock) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            var draft = await Find(db, project.Id, draftId);
            if (draft is null) return Results.NotFound();

            var actor = SessionValidation.UserId(http.User)!.Value;
            var now = clock.GetUtcNow().UtcDateTime;
            return await Retrying(async () =>
            {
                db.ChangeTracker.Clear();
                await using var tx = await db.Database.BeginTransactionAsync();
                var changed = await db.OutputVersions
                    .Where(v => v.Id == draftId && v.ProjectId == project.Id && v.State == OutputState.Draft)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(v => v.State, OutputState.Rejected)
                        .SetProperty(v => v.DecidedById, (Guid?)actor)
                        .SetProperty(v => v.DecidedAt, (DateTime?)now));
                if (changed == 0) return Conflict("not_ready");
                AuditLog.Add(db, clock, "output_draft_rejected", actor, Ip(http), project.Id,
                    $"kind:{OutputContent.Slug(draft.Kind)} run:{draft.AgentRunId}");
                await db.SaveChangesAsync();
                await tx.CommitAsync();
                return Results.NoContent();
            });
        });
    }

    // A version a run drafted in this project; what Burak typed himself is not one.
    private static Task<OutputVersion?> Find(AppDbContext db, Guid projectId, Guid draftId) =>
        db.OutputVersions.AsNoTracking()
            .Where(v => v.Id == draftId && v.ProjectId == projectId && v.AgentRunId != null).SingleOrDefaultAsync();

    // Approving never empties an output, and never moves a guide to another conversation.
    private static bool FitsDraft(OutputVersion draft, string content)
    {
        if (draft.Kind != OutputKind.NextGuide) return SpecialistOutput.SaysSomething(draft.Kind, content);
        var guide = OutputContent.Read<OutputContent.Guide>(content);
        return !guide.IsEmpty && guide.ConversationNumber == draft.ConversationNumber;
    }

    // Each draft with what it rests on (the run's lists and cited messages) and why it may be out
    // of date: a person wrote since its run read the discussion, or a version was approved since.
    private static async Task<List<object>> Describe(AppDbContext db, Guid projectId, List<OutputVersion> drafts)
    {
        if (drafts.Count == 0) return [];
        var runIds = drafts.Select(d => d.AgentRunId!.Value).ToList();
        var runs = await db.AgentRuns.AsNoTracking()
            .Where(r => r.ProjectId == projectId && runIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id);
        var sources = await SpecialistEndpoints.SourcesAsync(db, projectId, runs.Keys.ToList());
        var numbers = await db.Conversations.AsNoTracking().Where(c => c.ProjectId == projectId)
            .ToDictionaryAsync(c => c.Id, c => c.Number);
        var conversationIds = numbers.Keys.ToList();
        // The newest message a person wrote in each of the project's conversations.
        var newest = await db.Messages.AsNoTracking()
            .Where(m => conversationIds.Contains(m.ConversationId) && m.AuthorKind == MessageAuthorKind.Person)
            .GroupBy(m => m.ConversationId).Select(g => new { g.Key, Last = g.Max(m => m.Sequence) }).ToListAsync();

        var list = new List<object>();
        foreach (var draft in drafts)
        {
            // The run is gone when a person's data was removed by hand.
            if (!runs.TryGetValue(draft.AgentRunId!.Value, out var run) || run.ResultJson is null) continue;
            using var result = JsonDocument.Parse(run.ResultJson);
            JsonElement Part(string name) => result.RootElement.GetProperty(name).Clone();
            var read = numbers.GetValueOrDefault(run.ConversationId);
            list.Add(new
            {
                id = draft.Id,
                runId = run.Id,
                output = OutputContent.Slug(draft.Kind),
                conversationNumber = draft.ConversationNumber,
                content = JsonSerializer.Deserialize<JsonElement>(draft.ContentJson),
                said = Part("said"),
                inferred = Part("inferred"),
                open = Part("open"),
                sources = sources[run.Id],
                newMessages = newest.Any(x => numbers[x.Key] > read || (numbers[x.Key] == read && x.Last > run.SeenSequence)),
                newerVersion = await ApprovedOutputs.LatestNumberAsync(db, projectId, draft.Kind, draft.ConversationNumber)
                    > draft.BasedOnNumber,
                createdAt = draft.CreatedAt,
            });
        }
        return list;
    }
}

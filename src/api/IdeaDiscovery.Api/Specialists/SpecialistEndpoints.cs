using System.Text.Json;
using IdeaDiscovery.Api.Auth;
using IdeaDiscovery.Api.Conversations;
using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Lead;
using IdeaDiscovery.Api.Projects;
using IdeaDiscovery.Api.Summary;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static IdeaDiscovery.Api.Data.SqliteRetry;
using static IdeaDiscovery.Api.Summary.SummaryEndpoints;

namespace IdeaDiscovery.Api.Specialists;

// Burak's side of the private specialists (the Clarity Reviewer and the Domain Specialist): ask
// for a run and read the runs. Every route is under /consultant (the consultant policy), then
// ProjectAccess for the project, and every query is scoped by that project's id. A run is private:
// no route outside /consultant reads it, and nothing a run writes is posted or confirmed.
public static class SpecialistEndpoints
{
    public const int MaxTopicLength = 500;
    public const int ListLimit = 20;

    // The names the API uses for the roles; the only place that maps them.
    private static readonly Dictionary<string, AgentRole> Roles = new()
    {
        ["clarity_reviewer"] = AgentRole.ClarityReviewer,
        ["domain_specialist"] = AgentRole.DomainSpecialist,
    };

    private sealed record RunRequest(string? Role, string? Topic);

    public static void MapSpecialists(this IEndpointRouteBuilder app)
    {
        var consultant = app.MapGroup("/consultant").RequireAuthorization(SessionValidation.ConsultantPolicy);

        consultant.MapPost("/projects/{projectId:guid}/agent-runs", async (
            Guid projectId, HttpContext http, AppDbContext db, TimeProvider clock, LeadDraftCreator creator,
            SpecialistPrompts prompts) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();

            var body = await ReadBody<RunRequest>(http);
            if (body?.Role is not { } roleName || !Roles.TryGetValue(roleName, out var role)) return Invalid("invalid");
            // The topic belongs to the Domain Specialist: required there, refused for the reviewer.
            string? topic = null;
            if (role == AgentRole.DomainSpecialist)
            {
                topic = ConversationEndpoints.Clean(body.Topic, MaxTopicLength);
                if (topic is null) return Invalid("invalid");
            }
            else if (body.Topic is not null) return Invalid("invalid");

            if (!creator.Enabled) return Conflict("lead_unavailable");
            // The active conversation, else the latest, whatever its AI mode.
            var conversation = await SummaryChanges.CurrentConversation(db, project.Id);
            if (conversation is null) return Conflict("no_conversation");

            var actor = SessionValidation.UserId(http.User)!.Value;
            var now = clock.GetUtcNow().UtcDateTime;
            AgentRun? run = null;
            try
            {
                run = await Retrying(async () =>
                {
                    db.ChangeTracker.Clear(); // a retry must not add the run twice
                    await using var tx = await db.Database.BeginTransactionAsync();
                    if (await db.AgentRuns.AnyAsync(r => r.ProjectId == project.Id && r.Role == role
                            && (r.State == AgentRunState.Queued || r.State == AgentRunState.Drafting)))
                        return null;
                    var capped = await creator.IsCappedAsync(db, project.Id, now);
                    var created = new AgentRun
                    {
                        // A time-ordered id: runs asked in the same instant still list in the order they were asked.
                        Id = Guid.CreateVersion7(), ProjectId = project.Id, ConversationId = conversation.Id, Role = role,
                        Trigger = AgentRunTrigger.Consultant, Purpose = topic, RequestedById = actor,
                        State = capped ? AgentRunState.Failed : AgentRunState.Queued,
                        PromptVersion = prompts.Version(role),
                        FailureReason = capped ? LeadDraftCreator.CapReached : null,
                        CreatedAt = now, UpdatedAt = now,
                    };
                    db.AgentRuns.Add(created);
                    // The topic is Burak's words and stays out of the audit log.
                    AuditLog.Add(db, clock, "agent_run_requested", actor, Ip(http), project.Id,
                        $"run:{created.Id} role:{RoleName(role)} conversation:{conversation.Id}");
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
            if (run.State == AgentRunState.Queued) creator.Wake();
            var shown = await Describe(db, project.Id, [run]);
            return Results.Accepted(null, new { run = shown[0] });
        }).WithMetadata(new RequestSizeLimitAttribute(ConversationEndpoints.MaxBodyBytes));

        consultant.MapGet("/projects/{projectId:guid}/agent-runs", async (
            Guid projectId, HttpContext http, AppDbContext db) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            var runs = await db.AgentRuns.AsNoTracking().Where(r => r.ProjectId == project.Id)
                .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).Take(ListLimit).ToListAsync();
            return Results.Ok(new { runs = await Describe(db, project.Id, runs) });
        });
    }

    private static string RoleName(AgentRole role) => Roles.Single(x => x.Value == role).Key;

    private static async Task<List<object>> Describe(AppDbContext db, Guid projectId, List<AgentRun> runs)
    {
        if (runs.Count == 0) return [];
        var conversationIds = runs.Select(r => r.ConversationId).Distinct().ToList();
        var numbers = await db.Conversations.AsNoTracking()
            .Where(c => c.ProjectId == projectId && conversationIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Number);
        // The newest message a person wrote in each run's conversation: newer than the run read = stale.
        var newest = (await db.Messages.AsNoTracking()
            .Where(m => conversationIds.Contains(m.ConversationId) && m.AuthorKind == MessageAuthorKind.Person
                && db.Conversations.Any(c => c.Id == m.ConversationId && c.ProjectId == projectId))
            .GroupBy(m => m.ConversationId).Select(g => new { g.Key, Last = g.Max(m => m.Sequence) }).ToListAsync())
            .ToDictionary(x => x.Key, x => x.Last);

        var runIds = runs.Select(r => r.Id).ToList();
        var links = await db.AgentRunSources.AsNoTracking().Where(x => runIds.Contains(x.RunId)).ToListAsync();
        var messages = (await ConversationEndpoints.QueryMessages(
            db, projectId, null, 0, null, links.Select(x => x.MessageId).Distinct().ToList(), Languages.Default))
            .ToDictionary(m => m.Id);

        return runs.Select(r =>
        {
            var sources = links.Where(x => x.RunId == r.Id && messages.ContainsKey(x.MessageId))
                .Select(x => messages[x.MessageId]).OrderBy(m => m.Sequence)
                .Select(m => new
                {
                    number = m.Sequence,
                    writer = m.AuthorKind == MessageAuthorKind.Assistant ? LeadContext.AssistantName : m.DisplayName ?? "",
                    role = m.AuthorKind == MessageAuthorKind.Assistant ? "assistant"
                        : m.Role?.ToString().ToLowerInvariant() ?? "former participant",
                    text = m.Text,
                }).ToList();
            return (object)new
            {
                id = r.Id,
                role = RoleName(r.Role),
                trigger = Wire(r.Trigger),
                purpose = r.Purpose,
                conversation = numbers.GetValueOrDefault(r.ConversationId),
                state = Wire(r.State),
                failureReason = r.FailureReason,
                // Only a finished run read anything to be out of date.
                stale = r.State == AgentRunState.Done && newest.GetValueOrDefault(r.ConversationId) > r.SeenSequence,
                context = new
                {
                    firstMessage = r.ContextFirstSequence,
                    lastMessage = r.SeenSequence,
                    leftOut = r.ContextLeftOut,
                    summaryIncluded = r.SummaryIncluded,
                    instructionsVersion = r.InstructionsVersion,
                },
                result = r.ResultJson is null ? (JsonElement?)null : JsonDocument.Parse(r.ResultJson).RootElement.Clone(),
                sources,
                createdAt = r.CreatedAt,
                updatedAt = r.UpdatedAt,
            };
        }).ToList();
    }
}

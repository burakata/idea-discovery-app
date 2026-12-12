using System.Text.Json;
using IdeaDiscovery.Api.Auth;
using IdeaDiscovery.Api.Conversations;
using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Lead;
using IdeaDiscovery.Api.Outputs;
using IdeaDiscovery.Api.Projects;
using IdeaDiscovery.Api.Summary;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static IdeaDiscovery.Api.Data.SqliteRetry;
using static IdeaDiscovery.Api.Summary.SummaryEndpoints;

namespace IdeaDiscovery.Api.Specialists;

// Burak's side of the private specialists (the Clarity Reviewer, the Domain Specialist, the Summary
// Editor and the Visual Mapper; drafts of outputs are reviewed in Outputs/OutputDraftEndpoints.cs): ask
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
        ["summary_editor"] = AgentRole.SummaryEditor,
        ["visual_mapper"] = AgentRole.VisualMapper,
    };

    // Output asks for a draft of an output (Conversation: which conversation's guide); a comparison
    // may carry a Focus.
    private sealed record RunRequest(string? Role, string? Topic, string? Focus, string? Output, int? Conversation);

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
            // The topic belongs to the Domain Specialist: required there, refused for the others.
            string? topic = null;
            DraftTask? task = null;
            if (body.Output is not null || role is AgentRole.SummaryEditor or AgentRole.VisualMapper)
            {
                if (body.Topic is not null || OutputContent.KindOf(body.Output) is not { } kind) return Invalid("invalid");
                string? focus = null;
                if (body.Focus is not null)
                {
                    focus = ConversationEndpoints.Clean(body.Focus, DraftTask.MaxFocusLength);
                    if (focus is null || kind != OutputKind.SimilarBusinesses) return Invalid("invalid");
                }
                task = new DraftTask(kind, body.Conversation, focus);
                if (task.Role != role || (kind == OutputKind.NextGuide) != (body.Conversation is > 0)
                    || (kind != OutputKind.NextGuide && body.Conversation is not null)) return Invalid("invalid");
                topic = task.ToPurpose();
            }
            else if (body.Conversation is not null) return Invalid("invalid");
            else if (role == AgentRole.DomainSpecialist)
            {
                topic = ConversationEndpoints.Clean(body.Topic, MaxTopicLength);
                if (topic is null) return Invalid("invalid");
                if (body.Focus is not null) return Invalid("invalid");
            }
            else if (body.Topic is not null) return Invalid("invalid");
            // A focus (one of Burak's facilitator commands) belongs to the Clarity Reviewer, and is stored as the run's purpose.
            else if (body.Focus is not null)
            {
                if (!FacilitatorPrompts.ReviewerFocuses.Contains(body.Focus)) return Invalid("invalid");
                topic = body.Focus;
            }

            if (!creator.Enabled) return Conflict("lead_unavailable");
            // The active conversation, else the latest, whatever its AI mode.
            var conversation = await SummaryChanges.CurrentConversation(db, project.Id);
            if (conversation is null) return Conflict("no_conversation");
            if (task?.Conversation is { } guideFor && !await OutputEndpoints.MayGuide(db, project.Id, guideFor))
                return Conflict("conversation_not_active");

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
                        PromptVersion = prompts.Version(role, task),
                        FailureReason = capped ? LeadDraftCreator.CapReached : null,
                        CreatedAt = now, UpdatedAt = now,
                    };
                    db.AgentRuns.Add(created);
                    // The topic is Burak's words and stays out of the audit log.
                    AuditLog.Add(db, clock, "agent_run_requested", actor, Ip(http), project.Id,
                        $"run:{created.Id} role:{RoleName(role)} conversation:{conversation.Id}"
                        + (role == AgentRole.ClarityReviewer && topic is not null ? $" focus:{topic}" : "")
                        + (task is null ? "" : $" output:{task.Name}"));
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

        // Burak's choice to send a specialist's suggested owner-facing text on: it becomes an ordinary
        // Lead draft (Ready, waiting for him) that follows approve, edit, reject and redraft. Nothing
        // reaches owners until he approves it, whatever the AI mode.
        consultant.MapPost("/projects/{projectId:guid}/agent-runs/{runId:guid}/to-queue", async (
            Guid projectId, Guid runId, HttpContext http, AppDbContext db, TimeProvider clock, LeadDraftCreator creator) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            var run = await db.AgentRuns.AsNoTracking().SingleOrDefaultAsync(r => r.Id == runId && r.ProjectId == project.Id);
            if (run is null) return Results.NotFound();

            var suggestion = run.State == AgentRunState.Done ? OwnerText(run) : null;
            var conversation = await db.Conversations.AsNoTracking()
                .SingleAsync(c => c.Id == run.ConversationId && c.ProjectId == project.Id);
            if (conversation.State != ConversationState.Active) return Conflict("not_active");
            if (conversation.AiMode == AiMode.Off) return Conflict("ai_off");
            if (suggestion is null) return Conflict("nothing_to_send");

            var actor = SessionValidation.UserId(http.User)!.Value;
            var now = clock.GetUtcNow().UtcDateTime;
            LeadDraft? draft = null;
            try
            {
                draft = await Retrying(async () =>
                {
                    db.ChangeTracker.Clear(); // a retry must not add the draft twice
                    await using var tx = await db.Database.BeginTransactionAsync();
                    if (await db.LeadDrafts.AnyAsync(d => d.ConversationId == conversation.Id
                            && (d.State == LeadDraftState.Queued || d.State == LeadDraftState.Drafting || d.State == LeadDraftState.Ready)))
                        return null;
                    var language = suggestion.Value.Language
                        ?? await LeadDraftCreator.LanguageFor(db, project.Id, conversation.Id, null);
                    var created = new LeadDraft
                    {
                        Id = Guid.NewGuid(), ProjectId = project.Id, ConversationId = conversation.Id,
                        State = LeadDraftState.Ready, Trigger = LeadDraftTrigger.Specialist, Mode = conversation.AiMode,
                        RequestedById = actor, AgentRunId = run.Id, SeenSequence = run.SeenSequence,
                        PromptVersion = run.PromptVersion, InstructionsVersion = run.InstructionsVersion,
                        Language = language, Text = suggestion.Value.Text, OriginalText = suggestion.Value.Text,
                        CreatedAt = now, UpdatedAt = now,
                    };
                    db.LeadDrafts.Add(created);
                    AuditLog.Add(db, clock, "agent_run_sent_to_queue", actor, Ip(http), project.Id,
                        $"run:{run.Id} draft:{created.Id}");
                    await db.SaveChangesAsync();
                    await tx.CommitAsync();
                    return created;
                });
            }
            catch (DbUpdateException ex) when (IsUniqueViolation(ex))
            {
                return Conflict("draft_open"); // a parallel request opened one first
            }
            if (draft is null) return Conflict("draft_open");
            return Results.Accepted(null, new { draft = new { id = draft.Id, conversation = conversation.Number } });
        });
    }


    // The owner-facing words a finished run suggests, and their language (null when the result
    // names none). The reviewer's question, recap or acknowledgement; the specialist's explanation
    // then its question. Null when there is nothing to send.
    private static (string Text, string? Language)? OwnerText(AgentRun run)
    {
        // A draft of an output is approved on the idea page, never sent as a message.
        if (run.ResultJson is null || run.Role is AgentRole.SummaryEditor or AgentRole.VisualMapper
            || DraftTask.Of(run.Role, run.Purpose) is not null) return null;
        using var doc = JsonDocument.Parse(run.ResultJson);
        var root = doc.RootElement;
        string? Read(JsonElement e, string name) =>
            e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        if (run.Role == AgentRole.DomainSpecialist)
        {
            var explanation = Read(root, "explanation");
            var question = Read(root, "question");
            return string.IsNullOrWhiteSpace(explanation) || string.IsNullOrWhiteSpace(question)
                ? null : ($"{explanation}\n\n{question}", Read(root, "language"));
        }
        if (!root.TryGetProperty("nextAction", out var action) || action.ValueKind != JsonValueKind.Object) return null;
        var kind = Read(action, "kind");
        var text = Read(action, "text");
        return kind is "question" or "recap" or "acknowledge" && !string.IsNullOrWhiteSpace(text)
            ? (text, Read(action, "language")) : null;
    }

    internal static string RoleName(AgentRole role) => Roles.Single(x => x.Value == role).Key;

    // The messages each run cites, as written, oldest first. Every run id gets a list. The caller
    // has already taken the runs from this project.
    internal static async Task<Dictionary<Guid, List<object>>> SourcesAsync(AppDbContext db, Guid projectId, List<Guid> runIds)
    {
        var links = await db.AgentRunSources.AsNoTracking().Where(x => runIds.Contains(x.RunId)).ToListAsync();
        var messages = (await ConversationEndpoints.QueryMessages(
            db, projectId, null, 0, null, links.Select(x => x.MessageId).Distinct().ToList(), Languages.Default))
            .ToDictionary(m => m.Id);
        return runIds.ToDictionary(id => id, id => links.Where(x => x.RunId == id && messages.ContainsKey(x.MessageId))
            .Select(x => messages[x.MessageId]).OrderBy(m => m.Sequence)
            .Select(m => (object)new
            {
                number = m.Sequence,
                writer = m.AuthorKind == MessageAuthorKind.Assistant ? LeadContext.AssistantName : m.DisplayName ?? "",
                role = m.AuthorKind == MessageAuthorKind.Assistant ? "assistant"
                    : m.Role?.ToString().ToLowerInvariant() ?? "former participant",
                text = m.Text,
            }).ToList());
    }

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

        var sources = await SourcesAsync(db, projectId, runs.Select(r => r.Id).ToList());

        return runs.Select(r =>
        {
            var task = DraftTask.Of(r.Role, r.Purpose);
            return (object)new
            {
                id = r.Id,
                role = RoleName(r.Role),
                trigger = Wire(r.Trigger),
                purpose = task is null ? r.Purpose : task.Focus,
                output = task is null ? null : OutputContent.Slug(task.Kind),
                outputConversation = task?.Conversation,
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
                sources = sources[r.Id],
                createdAt = r.CreatedAt,
                updatedAt = r.UpdatedAt,
            };
        }).ToList();
    }
}

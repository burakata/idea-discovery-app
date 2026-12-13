using IdeaDiscovery.Api.Auth;
using IdeaDiscovery.Api.Conversations;
using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Projects;
using IdeaDiscovery.Api.Specialists;
using IdeaDiscovery.Api.Translations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static IdeaDiscovery.Api.Data.SqliteRetry;

namespace IdeaDiscovery.Api.Lead;

// Burak's side of the Lead: read its drafts, ask for one, approve (optionally
// edited), reject or redraft. Every route is under /consultant (the consultant
// policy), then ProjectAccess for the project, and every query is scoped by that
// project's id. Drafts are private: no route outside /consultant reads them, and
// only an approved draft becomes a Message that owners can read.
public static class LeadEndpoints
{
    // Decided drafts shown next to the open ones.
    private const int RecentCount = 20;

    // `options` is absent (keep the draft's), null or [] (a plain question), or Burak's edited list.
    private sealed record ApproveRequest(string? Text, System.Text.Json.JsonElement Options);

    // Web defaults, but a property other than `text` is refused, so a misspelt edit never approves the unedited draft.
    private static readonly System.Text.Json.JsonSerializerOptions ApproveOptions =
        new(System.Text.Json.JsonSerializerDefaults.Web)
        {
            UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        };

    public static void MapLead(this IEndpointRouteBuilder app)
    {
        var consultant = app.MapGroup("/consultant").RequireAuthorization(SessionValidation.ConsultantPolicy);

        consultant.MapGet("/projects/{projectId:guid}/drafts", async (Guid projectId, HttpContext http, AppDbContext db) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            var active = await db.Conversations.AsNoTracking()
                .Where(c => c.ProjectId == project.Id && c.State == ConversationState.Active)
                .Select(c => new { c.Id, c.Number }).SingleOrDefaultAsync();
            if (active is null) return Results.Ok(Array.Empty<object>());

            var rows = await db.LeadDrafts.AsNoTracking()
                .Where(d => d.ProjectId == project.Id && d.ConversationId == active.Id)
                .OrderByDescending(d => d.CreatedAt).ThenByDescending(d => d.UpdatedAt)
                .Take(RecentCount).ToListAsync();
            var latest = await LatestSequence(db, active.Id);
            // Who the Lead consulted, scoped to this project (a run id on a draft is never trusted alone).
            var consultIds = rows.Where(d => d.ConsultRunId is not null).Select(d => d.ConsultRunId!.Value).ToList();
            var consulted = await db.AgentRuns.AsNoTracking().Where(r => r.ProjectId == project.Id && consultIds.Contains(r.Id))
                .ToDictionaryAsync(r => r.Id, r => r.Role);
            // Drafts made in the same instant (a redraft and what it replaces): the open one first.
            return Results.Ok(rows.OrderByDescending(d => d.CreatedAt).ThenBy(d => IsOpen(d.State) ? 0 : 1)
                .Select(d => Describe(d, active.Number, latest,
                    d.ConsultRunId is { } run && consulted.TryGetValue(run, out var role) ? SpecialistEndpoints.RoleName(role) : null)));
        });

        consultant.MapPost("/projects/{projectId:guid}/conversations/{number}/lead", async (
            Guid projectId, string number, HttpContext http, AppDbContext db, LeadDraftCreator creator, TimeProvider clock) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            if (!int.TryParse(number, out var n)) return Results.NotFound();
            // The body is optional: no command is a plain ask. A command that is not one of the Lead's four is refused.
            var (command, valid) = await ReadCommand(http);
            if (!valid) return Invalid();
            var conversation = await db.Conversations.AsNoTracking()
                .Where(c => c.ProjectId == project.Id && c.Number == n).SingleOrDefaultAsync();
            if (conversation is null) return Results.NotFound();
            if (conversation.State != ConversationState.Active) return Conflict("conversation_not_active");
            if (conversation.AiMode == AiMode.Off) return Conflict("ai_off");

            var actor = SessionValidation.UserId(http.User)!.Value;
            var result = await Retrying(() => creator.CreateAsync(
                db, project.Id, conversation.Id, LeadDraftTrigger.Consultant, null, actor, command,
                d => AuditLog.Add(db, clock, "lead_asked", actor, Ip(http), project.Id,
                    $"draft:{d.Id}" + (command is null ? "" : $" command:{command}"))));
            switch (result.Kind)
            {
                case CreateKind.Created:
                    if (result.Draft!.State == LeadDraftState.Queued) creator.Wake();
                    return Results.Accepted(null, Describe(result.Draft, conversation.Number, 0, await ConsultRoleOf(db, project.Id, result.Draft)));
                case CreateKind.DraftOpen: return Conflict("draft_open");
                case CreateKind.ConversationNotActive: return Conflict("conversation_not_active");
                case CreateKind.AiOff: return Conflict("ai_off");
                default: return Conflict("lead_unavailable");
            }
        });

        // Only Burak changes the mode (this group). Off closes the open drafts in the same
        // transaction, so nothing written under the old mode can be approved or posted.
        consultant.MapPost("/projects/{projectId:guid}/conversations/{number}/ai-mode", async (
            Guid projectId, string number, HttpContext http, AppDbContext db, TimeProvider clock) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            if (!int.TryParse(number, out var n)) return Results.NotFound();
            var conversation = await db.Conversations.AsNoTracking()
                .Where(c => c.ProjectId == project.Id && c.Number == n).SingleOrDefaultAsync();
            if (conversation is null) return Results.NotFound();
            if (await ReadMode(http) is not { } mode) return Results.BadRequest(new { error = "invalid_mode" });

            var actor = SessionValidation.UserId(http.User)!.Value;
            var now = clock.GetUtcNow().UtcDateTime;
            var outcome = await Retrying(async () =>
            {
                db.ChangeTracker.Clear(); // a retry must not add the audit row twice
                await using var tx = await db.Database.BeginTransactionAsync();
                // The read and the one conditional update share a transaction (a busy or changed database
                // is retried), and only an Active conversation still in the old mode changes, so two
                // changes cannot both log.
                var current = await db.Conversations.AsNoTracking()
                    .Where(c => c.Id == conversation.Id && c.ProjectId == project.Id)
                    .Select(c => new { c.State, c.AiMode }).SingleAsync();
                if (current.State != ConversationState.Active) return "conversation_not_active";
                if (current.AiMode == mode) return "ok";
                var from = current.AiMode;
                var changed = await db.Conversations
                    .Where(c => c.Id == conversation.Id && c.ProjectId == project.Id
                        && c.State == ConversationState.Active && c.AiMode == from)
                    .ExecuteUpdateAsync(s => s.SetProperty(c => c.AiMode, mode));
                if (changed == 0) return "ok"; // a parallel change to the same conversation won
                if (mode == AiMode.Off) await LeadDraftCreator.CloseOpenAsync(db, project.Id, conversation.Id, now);
                AuditLog.Add(db, clock, "ai_mode_changed", actor, Ip(http), project.Id,
                    $"conversation:{conversation.Id} {Wire(from.ToString())} -> {Wire(mode.ToString())}");
                await db.SaveChangesAsync();
                await tx.CommitAsync();
                return "ok";
            });
            if (outcome != "ok") return Conflict(outcome);
            return Results.Ok(new { number = conversation.Number, aiMode = Wire(mode.ToString()) });
        });

        // Burak's ongoing "stay high-level" instruction for one conversation: on or off, audited, refused
        // once the conversation has finished. While on, every Lead request in it carries the instruction.
        consultant.MapPost("/projects/{projectId:guid}/conversations/{number}/stay-high-level", async (
            Guid projectId, string number, HttpContext http, AppDbContext db, TimeProvider clock) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            if (!int.TryParse(number, out var n)) return Results.NotFound();
            var conversation = await db.Conversations.AsNoTracking()
                .Where(c => c.ProjectId == project.Id && c.Number == n).SingleOrDefaultAsync();
            if (conversation is null) return Results.NotFound();
            if (await ReadOn(http) is not { } on) return Invalid();

            var actor = SessionValidation.UserId(http.User)!.Value;
            var outcome = await Retrying(async () =>
            {
                db.ChangeTracker.Clear(); // a retry must not add the audit row twice
                await using var tx = await db.Database.BeginTransactionAsync();
                var changed = await db.Conversations
                    .Where(c => c.Id == conversation.Id && c.ProjectId == project.Id && c.State == ConversationState.Active
                        && c.StayHighLevel != on)
                    .ExecuteUpdateAsync(s => s.SetProperty(c => c.StayHighLevel, on));
                if (changed == 0)
                    return await db.Conversations.AsNoTracking().AnyAsync(c =>
                        c.Id == conversation.Id && c.ProjectId == project.Id && c.State == ConversationState.Active)
                        ? "ok" : "conversation_not_active";
                AuditLog.Add(db, clock, "stay_high_level_changed", actor, Ip(http), project.Id,
                    $"conversation:{conversation.Id} {(on ? "on" : "off")}");
                await db.SaveChangesAsync();
                await tx.CommitAsync();
                return "ok";
            });
            if (outcome != "ok") return Conflict(outcome);
            return Results.Ok(new { number = conversation.Number, stayHighLevel = on });
        });

        consultant.MapPost("/projects/{projectId:guid}/drafts/{draftId:guid}/approve", async (
            Guid projectId, Guid draftId, HttpContext http, AppDbContext db, TimeProvider clock,
            TranslationQueue translations) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            var draft = await FindDraft(db, project.Id, draftId);
            if (draft is null) return Results.NotFound();

            // The text is checked like a message: 1 to 4000 characters, no control characters.
            string? edited = null;
            var body = await ReadBody(http);
            if (body is { Text: not null })
            {
                edited = ConversationEndpoints.Clean(body.Text);
                if (edited is null) return Invalid();
            }
            // A body that is there but cannot be read (bad JSON, another content type, chunked or not) never
            // falls back to the unedited draft.
            else if (body is null && HasBody(http.Request)) return Invalid();

            // The options: kept when the body has none, dropped for null or [], else checked like the Lead's.
            var options = LeadOptions.FromJson(draft.OptionsJson);
            if (body is not null)
                switch (body.Options.ValueKind)
                {
                    case System.Text.Json.JsonValueKind.Undefined: break;
                    case System.Text.Json.JsonValueKind.Null: options = null; break;
                    case System.Text.Json.JsonValueKind.Array when body.Options.GetArrayLength() == 0: options = null; break;
                    default:
                        options = LeadOptions.FromJsonElement(body.Options);
                        if (options is null) return Invalid();
                        break;
                }

            // A finished conversation takes nothing more, whatever the draft says; neither does an Off one.
            if (!await ConversationIsActive(db, project.Id, draft.ConversationId)) return Conflict("conversation_not_active");
            if (await ConversationIsOff(db, project.Id, draft.ConversationId)) return Conflict("ai_off");
            if (draft.State != LeadDraftState.Ready) return Conflict("draft_not_ready");

            var final = edited ?? draft.Text!;
            if (LeadOutput.IsNoReply(final) || LeadOutput.HasConsult(final)) return Invalid();
            var actor = SessionValidation.UserId(http.User)!.Value;
            var messageId = await LeadPublisher.PublishAsync(db, clock, new PublishRequest(
                draft, final, LeadDraftState.Ready, LeadDraftState.Approved,
                "lead_draft_approved", _ => $"draft:{draft.Id}", Ip(http), actor, Options: options));
            if (messageId is null)
            {
                db.ChangeTracker.Clear();
                if (await ConversationIsOff(db, project.Id, draft.ConversationId)) return Conflict("ai_off");
                return await ConversationIsActive(db, project.Id, draft.ConversationId)
                    ? Conflict("draft_not_ready")
                    : Conflict("conversation_not_active");
            }

            var number = await db.Conversations.AsNoTracking().Where(c => c.Id == draft.ConversationId)
                .Select(c => c.Number).SingleAsync();
            translations.Wake();
            var message = (await ConversationEndpoints.ReadMessages(
                db, project.Id, null, 0, messageId.Value, await ConversationEndpoints.ReaderLanguage(db, http.User))).Single();
            return Results.Created($"/projects/{project.Id}/conversations/{number}/messages/{messageId}", message.Body);
        }).WithMetadata(new RequestSizeLimitAttribute(ConversationEndpoints.MaxBodyBytes));

        consultant.MapPost("/projects/{projectId:guid}/drafts/{draftId:guid}/reject", async (
            Guid projectId, Guid draftId, HttpContext http, AppDbContext db, TimeProvider clock, AiSettings ai) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            var draft = await FindDraft(db, project.Id, draftId);
            if (draft is null) return Results.NotFound();
            if (draft.State == LeadDraftState.Published) return Conflict("draft_not_ready");

            var actor = SessionValidation.UserId(http.User)!.Value;
            var now = clock.GetUtcNow().UtcDateTime;
            var stuckBefore = StuckBefore(now, ai);
            return await Retrying(async () =>
            {
                db.ChangeTracker.Clear();
                await using var tx = await db.Database.BeginTransactionAsync();
                var changed = await db.LeadDrafts
                    .Where(d => d.Id == draft.Id && d.ProjectId == project.Id
                        && (d.State == LeadDraftState.Ready || d.State == LeadDraftState.NoReply || d.State == LeadDraftState.Failed
                            || (d.State == LeadDraftState.Drafting && d.UpdatedAt <= stuckBefore)))
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(d => d.State, LeadDraftState.Rejected)
                        .SetProperty(d => d.DecidedById, (Guid?)actor)
                        .SetProperty(d => d.DecidedAt, (DateTime?)now)
                        .SetProperty(d => d.UpdatedAt, now));
                if (changed == 0) return Conflict("draft_not_open");
                AuditLog.Add(db, clock, "lead_draft_rejected", actor, Ip(http), project.Id, $"draft:{draft.Id}");
                await db.SaveChangesAsync();
                await tx.CommitAsync();
                return Results.NoContent();
            });
        });

        consultant.MapPost("/projects/{projectId:guid}/drafts/{draftId:guid}/redraft", async (
            Guid projectId, Guid draftId, HttpContext http, AppDbContext db, LeadDraftCreator creator, TimeProvider clock, AiSettings ai) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            var draft = await FindDraft(db, project.Id, draftId);
            if (draft is null) return Results.NotFound();

            if (!await ConversationIsActive(db, project.Id, draft.ConversationId)) return Conflict("conversation_not_active");
            if (await ConversationIsOff(db, project.Id, draft.ConversationId)) return Conflict("ai_off");
            if (draft.State == LeadDraftState.Published) return Conflict("draft_not_ready");
            var latest = await LatestSequence(db, draft.ConversationId);
            var now = clock.GetUtcNow().UtcDateTime;
            var stuckBefore = StuckBefore(now, ai);
            if (!IsRedraftable(draft, latest, stuckBefore)) return Conflict("draft_not_redraftable");

            var actor = SessionValidation.UserId(http.User)!.Value;
            var from = draft.State;
            var result = await Retrying(async () =>
            {
                db.ChangeTracker.Clear();
                await using var tx = await db.Database.BeginTransactionAsync();
                // The old draft closes and the new one is queued together or not at all.
                var closed = await db.LeadDrafts
                    .Where(d => d.Id == draft.Id && d.ProjectId == project.Id && d.State == from
                        && (from != LeadDraftState.Drafting || d.UpdatedAt <= stuckBefore))
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(d => d.State, LeadDraftState.Closed)
                        .SetProperty(d => d.UpdatedAt, now));
                if (closed == 0) return new CreateResult(CreateKind.NotConfigured);
                var created = await creator.CreateAsync(
                    db, project.Id, draft.ConversationId,
                    // A specialist's draft is redrafted by the Lead as if Burak had asked for it, with no run behind it.
                    draft.Trigger == LeadDraftTrigger.Specialist ? LeadDraftTrigger.Consultant : draft.Trigger,
                    draft.AnswersMessageId, actor, draft.Command);
                if (created.Kind != CreateKind.Created) return created; // the transaction is not committed
                AuditLog.Add(db, clock, "lead_draft_redrafted", actor, Ip(http), project.Id,
                    $"draft:{draft.Id} new:{created.Draft!.Id}");
                await db.SaveChangesAsync();
                await tx.CommitAsync();
                return created;
            });

            switch (result.Kind)
            {
                case CreateKind.Created:
                    if (result.Draft!.State == LeadDraftState.Queued) creator.Wake();
                    var number = await db.Conversations.AsNoTracking().Where(c => c.Id == draft.ConversationId)
                        .Select(c => c.Number).SingleAsync();
                    return Results.Accepted(null, Describe(result.Draft, number, 0, await ConsultRoleOf(db, project.Id, result.Draft)));
                case CreateKind.DraftOpen: return Conflict("draft_open");
                case CreateKind.ConversationNotActive: return Conflict("conversation_not_active");
                case CreateKind.AiOff: return Conflict("ai_off");
                // The draft changed under us (another request decided it first).
                default: return Conflict("draft_not_redraftable");
            }
        });
    }

    private static bool IsOpen(LeadDraftState state) =>
        state is LeadDraftState.Queued or LeadDraftState.Drafting or LeadDraftState.Ready;

    // A draft still Drafting after twice the model's timeout has lost its result (the worker's
    // write failed): it can be rejected or redrafted. The worker only writes a result where the
    // row is still Drafting, so a late result is then discarded.
    private static DateTime StuckBefore(DateTime now, AiSettings ai) => now.AddSeconds(-2.0 * ai.TimeoutSeconds);

    // Failed and no-reply drafts, a ready one that the discussion has moved past, and a stuck one.
    private static bool IsRedraftable(LeadDraft draft, int latestSequence, DateTime stuckBefore) =>
        draft.State is LeadDraftState.Failed or LeadDraftState.NoReply
        || (draft.State == LeadDraftState.Ready && latestSequence > draft.SeenSequence)
        || (draft.State == LeadDraftState.Drafting && draft.UpdatedAt <= stuckBefore);

    // Scoped by the project the access check approved.
    private static Task<LeadDraft?> FindDraft(AppDbContext db, Guid projectId, Guid draftId) =>
        db.LeadDrafts.AsNoTracking().Where(d => d.Id == draftId && d.ProjectId == projectId).SingleOrDefaultAsync();

    private static Task<bool> ConversationIsActive(AppDbContext db, Guid projectId, Guid conversationId) =>
        db.Conversations.AsNoTracking().AnyAsync(c =>
            c.Id == conversationId && c.ProjectId == projectId && c.State == ConversationState.Active);

    private static Task<bool> ConversationIsOff(AppDbContext db, Guid projectId, Guid conversationId) =>
        db.Conversations.AsNoTracking().AnyAsync(c =>
            c.Id == conversationId && c.ProjectId == projectId && c.AiMode == AiMode.Off);

    private static async Task<int> LatestSequence(AppDbContext db, Guid conversationId) =>
        await db.Messages.AsNoTracking().Where(m => m.ConversationId == conversationId)
            .Select(m => (int?)m.Sequence).MaxAsync() ?? 0;

    private static async Task<string?> ConsultRoleOf(AppDbContext db, Guid projectId, LeadDraft d) =>
        d.ConsultRunId is not { } run ? null
        : await db.AgentRuns.AsNoTracking().Where(r => r.Id == run && r.ProjectId == projectId)
            .Select(r => (AgentRole?)r.Role).SingleOrDefaultAsync() is { } role ? SpecialistEndpoints.RoleName(role) : null;

    private static object Describe(LeadDraft d, int conversationNumber, int latestSequence, string? consultRole = null) => new
    {
        id = d.Id,
        conversationNumber,
        state = Wire(d.State.ToString()),
        text = d.Text,
        originalText = d.OriginalText,
        options = LeadOptions.FromJson(d.OptionsJson),
        language = d.Language,
        trigger = Wire(d.Trigger.ToString()),
        command = d.Command,
        mode = Wire(d.Mode.ToString()),
        publishedMessageId = d.PublishedMessageId,
        answersMessageId = d.AnswersMessageId,
        stale = d.State == LeadDraftState.Ready && latestSequence > d.SeenSequence,
        failureReason = d.FailureReason,
        consultRunId = d.ConsultRunId,
        consultRole = consultRole,
        createdAt = d.CreatedAt,
        updatedAt = d.UpdatedAt,
    };

    // NoReply becomes no_reply.
    private static string Wire(string name) =>
        string.Concat(name.Select((c, i) => char.IsUpper(c) ? (i > 0 ? "_" : "") + char.ToLowerInvariant(c) : c.ToString()));

    private static async Task<ApproveRequest?> ReadBody(HttpContext http)
    {
        try { return http.Request.HasJsonContentType() ? await http.Request.ReadFromJsonAsync<ApproveRequest>(ApproveOptions) : null; }
        catch (System.Text.Json.JsonException) { return null; }
        catch (BadHttpRequestException ex) when (ex.StatusCode != StatusCodes.Status413PayloadTooLarge) { return null; }
    }

    internal static bool HasBody(HttpRequest request) =>
        request.ContentLength > 0
        || request.Headers.ContainsKey(Microsoft.Net.Http.Headers.HeaderNames.TransferEncoding)
        || request.HttpContext.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true;

    private static IResult Conflict(string error) => Results.Conflict(new { error });

    // The exact lowercase name of a mode in a JSON string; anything else is null.
    private static async Task<AiMode?> ReadMode(HttpContext http)
    {
        try
        {
            if (!http.Request.HasJsonContentType()) return null;
            var body = await http.Request.ReadFromJsonAsync<System.Text.Json.JsonElement>();
            if (body.ValueKind != System.Text.Json.JsonValueKind.Object
                || !body.TryGetProperty("mode", out var value)
                || value.ValueKind != System.Text.Json.JsonValueKind.String) return null;
            return value.GetString() switch
            {
                "off" => AiMode.Off,
                "review" => AiMode.Review,
                "automatic" => AiMode.Automatic,
                _ => null,
            };
        }
        catch (System.Text.Json.JsonException) { return null; }
        catch (BadHttpRequestException ex) when (ex.StatusCode != StatusCodes.Status413PayloadTooLarge) { return null; }
    }

    // The ask's optional body: { "command": "clarify" }. Valid is false for a body that cannot be read or a command
    // that is not one of the Lead's four.
    private static async Task<(string? Command, bool Valid)> ReadCommand(HttpContext http)
    {
        if (http.Request.ContentLength is null or 0 && !http.Request.Headers.ContainsKey(Microsoft.Net.Http.Headers.HeaderNames.TransferEncoding))
            return (null, true);
        try
        {
            if (!http.Request.HasJsonContentType()) return (null, false);
            var body = await http.Request.ReadFromJsonAsync<System.Text.Json.JsonElement>();
            if (body.ValueKind != System.Text.Json.JsonValueKind.Object) return (null, false);
            if (!body.TryGetProperty("command", out var value) || value.ValueKind == System.Text.Json.JsonValueKind.Null)
                return (null, true);
            return value.ValueKind == System.Text.Json.JsonValueKind.String
                && value.GetString() is { } key && FacilitatorPrompts.LeadCommands.Contains(key)
                ? (key, true) : (null, false);
        }
        catch (System.Text.Json.JsonException) { return (null, false); }
        catch (BadHttpRequestException ex) when (ex.StatusCode != StatusCodes.Status413PayloadTooLarge) { return (null, false); }
    }

    // { "on": true } or { "on": false }; anything else is null.
    private static async Task<bool?> ReadOn(HttpContext http)
    {
        try
        {
            if (!http.Request.HasJsonContentType()) return null;
            var body = await http.Request.ReadFromJsonAsync<System.Text.Json.JsonElement>();
            if (body.ValueKind != System.Text.Json.JsonValueKind.Object || !body.TryGetProperty("on", out var value)) return null;
            return value.ValueKind switch
            {
                System.Text.Json.JsonValueKind.True => true,
                System.Text.Json.JsonValueKind.False => false,
                _ => null,
            };
        }
        catch (System.Text.Json.JsonException) { return null; }
        catch (BadHttpRequestException ex) when (ex.StatusCode != StatusCodes.Status413PayloadTooLarge) { return null; }
    }

    private static IResult Invalid() => Results.BadRequest(new { error = "invalid_request" });

    private static string? Ip(HttpContext http) => http.Connection.RemoteIpAddress?.ToString();
}

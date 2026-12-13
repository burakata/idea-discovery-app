using IdeaDiscovery.Api.Auth;
using IdeaDiscovery.Api.Conversations;
using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Projects;
using IdeaDiscovery.Api.Translations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static IdeaDiscovery.Api.Data.SqliteRetry;
using Outcome = IdeaDiscovery.Api.Summary.SummaryChanges.Outcome;

namespace IdeaDiscovery.Api.Summary;

// The shared summary: statements in three groups, owners' Right / Not right reactions,
// and Burak's add, confirm, edit and remove. Every route first asks ProjectAccess for
// the project, then scopes every query by that project's id. Only Burak's routes can
// change a statement; only an owner's routes can react, and only while it is Early.
public static class SummaryEndpoints
{
    public const int MaxTextLength = 1000;

    private sealed record ReactionRequest(int Version, string? Kind, string? Correction);

    private sealed record StatementRequest(
        Dictionary<string, string?>? Text, string? Group, string? Source, List<Guid>? SaidBy);

    public static void MapSummary(this IEndpointRouteBuilder app)
    {
        app.MapGet("/projects/{projectId:guid}/summary", async (Guid projectId, HttpContext http, AppDbContext db) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            return Results.Ok(new { statements = await Read(db, http.User, project.Id) });
        });

        app.MapPost("/projects/{projectId:guid}/summary/{statementId:guid}/reaction", async (
            Guid projectId, Guid statementId, HttpContext http, AppDbContext db, TimeProvider clock,
            TranslationQueue translations) =>
        {
            if (http.Request.ContentLength > ConversationEndpoints.MaxBodyBytes)
                return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            if (ProjectAccess.IsConsultant(http.User)) return Refused("consultant_cannot_react");

            var body = await ReadBody<ReactionRequest>(http);
            if (body is null || body.Version < 1 || !TryParse<SummaryReactionKind>(body.Kind, out var kind)) return Invalid();
            var correction = string.IsNullOrWhiteSpace(body.Correction)
                ? null : ConversationEndpoints.Clean(body.Correction, MaxTextLength);
            if (!string.IsNullOrWhiteSpace(body.Correction) && (correction is null || kind != SummaryReactionKind.NotRight))
                return Invalid();
            return await React(db, http, clock, translations, project.Id, statementId, body.Version, kind, correction);
        }).RequireRateLimiting(ConversationEndpoints.PostRateLimit)
          .WithMetadata(new RequestSizeLimitAttribute(ConversationEndpoints.MaxBodyBytes));

        app.MapPost("/projects/{projectId:guid}/summary/{statementId:guid}/reaction/remove", async (
            Guid projectId, Guid statementId, HttpContext http, AppDbContext db, TimeProvider clock,
            TranslationQueue translations) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            if (ProjectAccess.IsConsultant(http.User)) return Refused("consultant_cannot_react");
            var body = await ReadBody<ReactionRequest>(http);
            if (body is null || body.Version < 1) return Invalid();
            return await React(db, http, clock, translations, project.Id, statementId, body.Version, null, null);
        }).RequireRateLimiting(ConversationEndpoints.PostRateLimit)
          .WithMetadata(new RequestSizeLimitAttribute(ConversationEndpoints.MaxBodyBytes));

        var consultant = app.MapGroup("/consultant").RequireAuthorization(SessionValidation.ConsultantPolicy);

        consultant.MapPost("/projects/{projectId:guid}/summary", async (
            Guid projectId, HttpContext http, AppDbContext db, TimeProvider clock) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            var body = await ReadBody<StatementRequest>(http);
            if (body is null || !TryParse<SummaryGroup>(body.Group, out var group)
                || group == SummaryGroup.Confirmed || !TryParse<SummarySource>(body.Source, out var source))
                return Invalid();
            var texts = SummaryChanges.CleanTexts(body.Text, out var textError);
            if (texts is null) return Invalid(textError!);
            var speakers = body.SaidBy?.Distinct().ToList() ?? [];
            if (!await SummaryChanges.AllOwnersOf(db, project.Id, speakers)) return Invalid("unknown_speaker");

            var actor = SessionValidation.UserId(http.User)!.Value;
            var now = clock.GetUtcNow().UtcDateTime;
            var id = Guid.Empty;
            await Retrying(async () =>
            {
                db.ChangeTracker.Clear(); // a retry must not add the rows twice
                var conversationId = (await SummaryChanges.CurrentConversation(db, project.Id))?.Id;
                id = SummaryChanges.StageAdd(db, project.Id, conversationId, group, source, texts, speakers, actor, now);
                AuditLog.Add(db, clock, "summary_statement_added", actor, Ip(http), project.Id, $"statement:{id} version:1");
                await db.SaveChangesAsync();
                return 0;
            });
            return Results.Created($"/projects/{project.Id}/summary", (await Read(db, http.User, project.Id, id)).Single());
        }).WithMetadata(new RequestSizeLimitAttribute(ConversationEndpoints.MaxBodyBytes));

        consultant.MapPost("/projects/{projectId:guid}/summary/{statementId:guid}/confirm", async (
            Guid projectId, Guid statementId, HttpContext http, AppDbContext db, TimeProvider clock) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            return await Change(db, http, clock, project.Id, statementId, "summary_statement_confirmed",
                (s, actor, now) =>
                {
                    if (s.Group != SummaryGroup.Early) return Task.FromResult(new Outcome(Conflict("not_early"), false));
                    s.Group = SummaryGroup.Confirmed;
                    s.ConfirmedById = actor;
                    s.ConfirmedAt = now;
                    s.UpdatedAt = now;
                    return Task.FromResult(new Outcome(null, true));
                });
        });

        consultant.MapPost("/projects/{projectId:guid}/summary/{statementId:guid}/edit", async (
            Guid projectId, Guid statementId, HttpContext http, AppDbContext db, TimeProvider clock) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            var body = await ReadBody<StatementRequest>(http);
            if (body is null) return Invalid();
            SummaryGroup? group = null;
            if (body.Group is not null)
            {
                if (!TryParse<SummaryGroup>(body.Group, out var g)) return Invalid();
                group = g;
            }
            SummarySource? source = null;
            if (body.Source is not null)
            {
                if (!TryParse<SummarySource>(body.Source, out var s)) return Invalid();
                source = s;
            }
            var texts = SummaryChanges.CleanTexts(body.Text, out var textError);
            if (texts is null) return Invalid(textError!);
            var edit = new SummaryChanges.EditRequest(group, source, texts, body.SaidBy?.Distinct().ToList());
            return await Change(db, http, clock, project.Id, statementId, "summary_statement_edited",
                async (s, actor, now) =>
                    await SummaryChanges.ApplyEditAsync(
                        db, s, (await SummaryChanges.CurrentConversation(db, s.ProjectId))?.Id, actor, now, edit));
        }).WithMetadata(new RequestSizeLimitAttribute(ConversationEndpoints.MaxBodyBytes));

        consultant.MapPost("/projects/{projectId:guid}/summary/{statementId:guid}/remove", async (
            Guid projectId, Guid statementId, HttpContext http, AppDbContext db, TimeProvider clock) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            return await Change(db, http, clock, project.Id, statementId, "summary_statement_removed",
                (s, actor, now) =>
                {
                    s.RemovedById = actor;
                    s.RemovedAt = now;
                    return Task.FromResult(new Outcome(null, true));
                }, returnStatement: false);
        });
    }

    // One change by Burak to a statement of this project, with its audit row, in one transaction.
    private static async Task<IResult> Change(
        AppDbContext db, HttpContext http, TimeProvider clock, Guid projectId, Guid statementId, string action,
        Func<SummaryStatement, Guid, DateTime, Task<Outcome>> apply, bool returnStatement = true)
    {
        var actor = SessionValidation.UserId(http.User)!.Value;
        var now = clock.GetUtcNow().UtcDateTime;
        var refusal = await Retrying<IResult?>(async () =>
        {
            db.ChangeTracker.Clear(); // a retry must not add the audit row twice
            await using var tx = await db.Database.BeginTransactionAsync();
            var statement = await db.SummaryStatements
                .Where(s => s.Id == statementId && s.ProjectId == projectId && s.RemovedAt == null)
                .SingleOrDefaultAsync();
            if (statement is null) return Results.NotFound();
            var outcome = await apply(statement, actor, now);
            if (outcome.Refusal is not null) return outcome.Refusal;
            if (outcome.Changed)
            {
                AuditLog.Add(db, clock, action, actor, Ip(http), projectId, $"statement:{statement.Id} version:{statement.Version}");
                await db.SaveChangesAsync();
                await tx.CommitAsync();
            }
            return null;
        });
        if (refusal is not null) return refusal;
        return returnStatement ? Results.Ok((await Read(db, http.User, projectId, statementId)).Single()) : Results.NoContent();
    }

    // An owner's reaction (kind) or its removal (kind null) on an Early statement of this project.
    private static async Task<IResult> React(
        AppDbContext db, HttpContext http, TimeProvider clock, TranslationQueue translations, Guid projectId,
        Guid statementId, int version, SummaryReactionKind? kind, string? correction)
    {
        var reactor = SessionValidation.UserId(http.User)!.Value;
        var now = clock.GetUtcNow().UtcDateTime;
        var language = await ConversationEndpoints.ReaderLanguage(db, http.User);

        async Task<IResult?> Write()
        {
            db.ChangeTracker.Clear();
            await using var tx = await db.Database.BeginTransactionAsync();
            // Removed from the project after the access check: refuse like any non-member.
            if (!await db.ProjectMembers.AnyAsync(m => m.ProjectId == projectId && m.UserId == reactor))
                return Results.NotFound();
            var statement = await db.SummaryStatements.AsNoTracking()
                .Where(s => s.Id == statementId && s.ProjectId == projectId && s.RemovedAt == null)
                .SingleOrDefaultAsync();
            if (statement is null) return Results.NotFound();
            if (statement.Group != SummaryGroup.Early) return Conflict("not_early");
            // An answer belongs to the wording the owner saw. Check it under the write lock.
            if (statement.Version != version) return Conflict("statement_changed");

            var reaction = await db.SummaryReactions
                .SingleOrDefaultAsync(r => r.StatementId == statementId && r.UserId == reactor);
            // The same words again (sent from another UI language) keep their label and translations.
            var sameWords = reaction is not null && correction is not null && reaction.Correction == correction;
            // Translations belong to the words they translate: when the correction changes or goes, they
            // go, but the model calls they cost stay counted in the daily cap.
            if (reaction is not null && !(kind is not null && sameWords))
            {
                var spent = await db.SummaryCorrectionTranslations.AsNoTracking().Where(t => t.ReactionId == reaction.Id).ToListAsync();
                db.TranslationSpends.AddRange(spent.Select(t => new TranslationSpend
                {
                    Id = Guid.NewGuid(), UserId = reaction.UserId, Attempts = t.Attempts, At = t.UpdatedAt,
                }));
                await db.SummaryCorrectionTranslations.Where(t => t.ReactionId == reaction.Id).ExecuteDeleteAsync();
            }
            if (kind is null)
            {
                if (reaction is not null) db.SummaryReactions.Remove(reaction);
            }
            else
            {
                if (reaction is null)
                {
                    reaction = new SummaryReaction
                    {
                        Id = Guid.NewGuid(), StatementId = statementId, UserId = reactor, CreatedAt = now,
                    };
                    db.SummaryReactions.Add(reaction);
                }
                reaction.Kind = kind.Value;
                reaction.Correction = correction;
                if (!sameWords) reaction.CorrectionLanguage = correction is null ? null : language;
                reaction.StatementVersion = statement.Version;
                reaction.UpdatedAt = now;
            }
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            if (correction is not null) translations.Wake();
            return null;
        }

        IResult? refusal;
        try { refusal = await Retrying(Write); }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            // The same owner reacted twice at the same moment: the second write updates the first.
            refusal = await Retrying(Write);
        }
        if (refusal is not null) return refusal;
        return Results.Ok((await Read(db, http.User, projectId, statementId)).Single());
    }

    // One statement as the room reads it. Burak's read also has `sources`, the messages the
    // statement rests on; an owner's read has no such property at all.
    private sealed record StatementView(
        Guid Id, string Group, Dictionary<string, string> Text, string Source, int? ConversationNumber,
        List<object> SaidBy, int Version, DateTime CreatedAt, DateTime UpdatedAt, DateTime? ConfirmedAt,
        string? ConfirmedByName, List<object> Reactions,
        [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        List<object>? Sources);

    // The statements of one project, not removed, oldest first, or just one of them.
    internal static async Task<List<object>> Read(
        AppDbContext db, System.Security.Claims.ClaimsPrincipal user, Guid projectId, Guid? statementId = null)
    {
        var readerLanguage = await ConversationEndpoints.ReaderLanguage(db, user);
        var statements = await db.SummaryStatements.AsNoTracking()
            .Where(s => s.ProjectId == projectId && s.RemovedAt == null && (statementId == null || s.Id == statementId))
            .OrderBy(s => s.CreatedAt).ThenBy(s => s.Id).ToListAsync();
        var ids = statements.Select(s => s.Id).ToList();
        var reactions = await db.SummaryReactions.AsNoTracking()
            .Where(r => ids.Contains(r.StatementId)).OrderBy(r => r.CreatedAt).ThenBy(r => r.Id).ToListAsync();
        var speakers = await db.SummaryStatementSpeakers.AsNoTracking()
            .Where(x => ids.Contains(x.StatementId)).ToListAsync();
        var versions = await db.SummaryStatementVersions.AsNoTracking()
            .Where(v => ids.Contains(v.StatementId)).ToListAsync();

        var peopleIds = reactions.Select(r => r.UserId).Concat(speakers.Select(x => x.UserId))
            .Concat(statements.Where(s => s.ConfirmedById != null).Select(s => s.ConfirmedById!.Value))
            .Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => peopleIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName);
        var members = (await db.ProjectMembers.AsNoTracking()
            .Where(m => m.ProjectId == projectId && peopleIds.Contains(m.UserId))
            .Select(m => m.UserId).ToListAsync()).ToHashSet();
        // The Done translation of each correction into the reader's language, if there is one.
        var reactionIds = reactions.Select(r => r.Id).ToList();
        var correctionTranslations = await db.SummaryCorrectionTranslations.AsNoTracking()
            .Where(t => reactionIds.Contains(t.ReactionId) && t.Language == readerLanguage && t.State == TranslationState.Done)
            .ToDictionaryAsync(t => t.ReactionId, t => t.Text);
        var conversationIds = statements.Where(s => s.ConversationId != null).Select(s => s.ConversationId!.Value).Distinct().ToList();
        var numbers = await db.Conversations.AsNoTracking()
            .Where(c => c.ProjectId == projectId && conversationIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Number);

        // Only Burak sees where a statement came from.
        var sources = ProjectAccess.IsConsultant(user)
            ? await SummarySources.ReadAsync(db, projectId, ids, readerLanguage)
            : null;

        object Person(Guid id) => new { id, name = names.GetValueOrDefault(id, ""), left = !members.Contains(id) };
        Dictionary<string, string> TextOf(Func<string, string> text) => Languages.All.ToDictionary(l => l, text);

        return statements.Select(s => (object)new StatementView(
            s.Id,
            Wire(s.Group),
            TextOf(s.Text),
            Wire(s.Source),
            s.ConversationId is { } c && numbers.TryGetValue(c, out var n) ? n : null,
            speakers.Where(x => x.StatementId == s.Id).Select(x => Person(x.UserId)).ToList(),
            s.Version,
            s.CreatedAt,
            s.UpdatedAt,
            s.ConfirmedAt,
            s.ConfirmedById is { } by ? names.GetValueOrDefault(by, "") : null,
            reactions.Where(r => r.StatementId == s.Id).Select(r => (object)new
            {
                personId = r.UserId,
                name = names.GetValueOrDefault(r.UserId, ""),
                left = !members.Contains(r.UserId),
                kind = Wire(r.Kind),
                correction = r.Correction is null ? null : new
                {
                    text = r.Correction,
                    language = r.CorrectionLanguage,
                    translation = correctionTranslations.GetValueOrDefault(r.Id),
                },
                earlierText = r.StatementVersion == s.Version
                    ? null
                    : versions.FirstOrDefault(v => v.StatementId == s.Id && v.Version == r.StatementVersion) is { } v
                        ? TextOf(v.Text) : null,
                updatedAt = r.UpdatedAt,
            }).ToList(),
            sources?.GetValueOrDefault(s.Id) ?? (sources is null ? null : []))).ToList();
    }

    // Names, not numbers: "Early", "early" and "InPerson" are fine, "1" is not.
    internal static bool TryParse<T>(string? raw, out T value) where T : struct, Enum =>
        Enum.TryParse(raw, ignoreCase: true, out value) && raw is not null && char.IsLetter(raw[0])
            && Enum.IsDefined(value);

    internal static string Wire(Enum value)
    {
        var name = value.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    internal static async Task<T?> ReadBody<T>(HttpContext http) where T : class
    {
        try { return http.Request.HasJsonContentType() ? await http.Request.ReadFromJsonAsync<T>() : null; }
        catch (System.Text.Json.JsonException) { return null; }
        catch (BadHttpRequestException ex) when (ex.StatusCode != StatusCodes.Status413PayloadTooLarge) { return null; }
    }

    internal static IResult Conflict(string error) => Results.Conflict(new { error });

    internal static IResult Invalid(string error = "invalid_request") => Results.BadRequest(new { error });

    private static IResult Refused(string error) => Results.Json(new { error }, statusCode: StatusCodes.Status403Forbidden);

    internal static string? Ip(HttpContext http) => http.Connection.RemoteIpAddress?.ToString();
}

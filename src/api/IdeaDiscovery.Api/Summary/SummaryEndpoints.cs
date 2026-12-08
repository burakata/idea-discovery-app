using IdeaDiscovery.Api.Auth;
using IdeaDiscovery.Api.Conversations;
using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Projects;
using IdeaDiscovery.Api.Translations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static IdeaDiscovery.Api.Data.SqliteRetry;

namespace IdeaDiscovery.Api.Summary;

// The shared summary: statements in three groups, owners' Right / Not right reactions,
// and Burak's add, confirm, edit and remove. Every route first asks ProjectAccess for
// the project, then scopes every query by that project's id. Only Burak's routes can
// change a statement; only an owner's routes can react, and only while it is Early.
public static class SummaryEndpoints
{
    public const int MaxTextLength = 1000;

    private sealed record ReactionRequest(string? Kind, string? Correction);

    private sealed record StatementRequest(
        Dictionary<string, string?>? Text, string? Group, string? Source, List<Guid>? SaidBy);

    private sealed record Outcome(IResult? Refusal, bool Changed);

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
            if (body is null || !TryParse<SummaryReactionKind>(body.Kind, out var kind)) return Invalid();
            var correction = string.IsNullOrWhiteSpace(body.Correction)
                ? null : ConversationEndpoints.Clean(body.Correction, MaxTextLength);
            if (!string.IsNullOrWhiteSpace(body.Correction) && (correction is null || kind != SummaryReactionKind.NotRight))
                return Invalid();
            return await React(db, http, clock, translations, project.Id, statementId, kind, correction);
        }).RequireRateLimiting(ConversationEndpoints.PostRateLimit)
          .WithMetadata(new RequestSizeLimitAttribute(ConversationEndpoints.MaxBodyBytes));

        app.MapPost("/projects/{projectId:guid}/summary/{statementId:guid}/reaction/remove", async (
            Guid projectId, Guid statementId, HttpContext http, AppDbContext db, TimeProvider clock,
            TranslationQueue translations) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            if (ProjectAccess.IsConsultant(http.User)) return Refused("consultant_cannot_react");
            return await React(db, http, clock, translations, project.Id, statementId, null, null);
        }).RequireRateLimiting(ConversationEndpoints.PostRateLimit);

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
            var texts = CleanTexts(body.Text, out var textError);
            if (texts is null) return Invalid(textError!);
            var speakers = body.SaidBy?.Distinct().ToList() ?? [];
            if (!await AllOwnersOf(db, project.Id, speakers)) return Invalid("unknown_speaker");

            var actor = SessionValidation.UserId(http.User)!.Value;
            var now = clock.GetUtcNow().UtcDateTime;
            var id = Guid.NewGuid();
            await Retrying(async () =>
            {
                db.ChangeTracker.Clear(); // a retry must not add the rows twice
                var conversationId = await CurrentConversation(db, project.Id);
                var statement = new SummaryStatement
                {
                    Id = id, ProjectId = project.Id, ConversationId = conversationId, Group = group, Source = source,
                    Version = 1, CreatedById = actor, CreatedAt = now, UpdatedAt = now,
                };
                var version = new SummaryStatementVersion
                {
                    Id = Guid.NewGuid(), StatementId = id, Version = 1, ChangedById = actor, ChangedAt = now,
                    ConversationId = conversationId,
                };
                foreach (var (language, text) in texts)
                {
                    statement.SetText(language, text);
                    version.SetText(language, text);
                }
                db.SummaryStatements.Add(statement);
                db.SummaryStatementVersions.Add(version);
                db.SummaryStatementSpeakers.AddRange(speakers.Select(u => new SummaryStatementSpeaker { StatementId = id, UserId = u }));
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
            var texts = CleanTexts(body.Text, out var textError);
            if (texts is null) return Invalid(textError!);
            var speakers = body.SaidBy?.Distinct().ToList();
            return await Change(db, http, clock, project.Id, statementId, "summary_statement_edited",
                async (s, actor, now) =>
                {
                    // Confirmed stays Confirmed, and nothing is moved to Confirmed here.
                    if (group is { } g && (g == SummaryGroup.Confirmed || s.Group == SummaryGroup.Confirmed))
                        return new Outcome(Conflict("cannot_change_group"), false);

                    var changed = false;
                    if (group is { } newGroup && newGroup != s.Group) { s.Group = newGroup; changed = true; }
                    if (source is { } newSource && newSource != s.Source) { s.Source = newSource; changed = true; }
                    if (Languages.All.Any(l => s.Text(l) != texts[l]))
                    {
                        s.Version++;
                        var version = new SummaryStatementVersion
                        {
                            Id = Guid.NewGuid(), StatementId = s.Id, Version = s.Version, ChangedById = actor,
                            ChangedAt = now, ConversationId = await CurrentConversation(db, s.ProjectId),
                        };
                        foreach (var (language, text) in texts)
                        {
                            s.SetText(language, text);
                            version.SetText(language, text);
                        }
                        db.SummaryStatementVersions.Add(version);
                        changed = true;
                        // Burak's edit of a confirmed statement is his confirmation of the new wording.
                        if (s.Group == SummaryGroup.Confirmed) { s.ConfirmedById = actor; s.ConfirmedAt = now; }
                    }
                    if (speakers is not null)
                    {
                        var current = await db.SummaryStatementSpeakers.Where(x => x.StatementId == s.Id).ToListAsync();
                        var gone = current.Where(x => !speakers.Contains(x.UserId)).ToList();
                        var added = speakers.Where(u => current.All(x => x.UserId != u)).ToList();
                        // Only a newly named person must be an owner now; one who has since left may stay named.
                        if (!await AllOwnersOf(db, s.ProjectId, added)) return new Outcome(Invalid("unknown_speaker"), false);
                        db.SummaryStatementSpeakers.RemoveRange(gone);
                        db.SummaryStatementSpeakers.AddRange(added.Select(u => new SummaryStatementSpeaker { StatementId = s.Id, UserId = u }));
                        changed |= gone.Count > 0 || added.Count > 0;
                    }
                    if (changed) s.UpdatedAt = now;
                    return new Outcome(null, changed);
                });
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
        Guid statementId, SummaryReactionKind? kind, string? correction)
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
                    Id = Guid.NewGuid(), Attempts = t.Attempts, At = t.UpdatedAt,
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

    // The statements of one project, not removed, oldest first, or just one of them.
    private static async Task<List<object>> Read(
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

        object Person(Guid id) => new { id, name = names.GetValueOrDefault(id, ""), left = !members.Contains(id) };
        Dictionary<string, string> TextOf(Func<string, string> text) => Languages.All.ToDictionary(l => l, text);

        return statements.Select(s => (object)new
        {
            id = s.Id,
            group = Wire(s.Group),
            text = TextOf(s.Text),
            source = Wire(s.Source),
            conversationNumber = s.ConversationId is { } c && numbers.TryGetValue(c, out var n) ? (int?)n : null,
            saidBy = speakers.Where(x => x.StatementId == s.Id).Select(x => Person(x.UserId)).ToList(),
            version = s.Version,
            createdAt = s.CreatedAt,
            updatedAt = s.UpdatedAt,
            confirmedAt = s.ConfirmedAt,
            confirmedByName = s.ConfirmedById is { } by ? names.GetValueOrDefault(by, "") : null,
            reactions = reactions.Where(r => r.StatementId == s.Id).Select(r => new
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
        }).ToList();
    }

    // The active conversation, else the project's latest by number, else none.
    private static Task<Guid?> CurrentConversation(AppDbContext db, Guid projectId) =>
        db.Conversations.AsNoTracking().Where(c => c.ProjectId == projectId)
            .OrderBy(c => c.State == ConversationState.Active ? 0 : 1).ThenByDescending(c => c.Number)
            .Select(c => (Guid?)c.Id).FirstOrDefaultAsync();

    // Every one of them is an owner of this project now.
    private static async Task<bool> AllOwnersOf(AppDbContext db, Guid projectId, List<Guid> userIds) =>
        userIds.Count == 0 || await db.ProjectMembers.CountAsync(
            m => m.ProjectId == projectId && m.Role == MemberRole.Owner && userIds.Contains(m.UserId)) == userIds.Count;

    // One cleaned text for every language, or null with the error code.
    private static Dictionary<string, string>? CleanTexts(Dictionary<string, string?>? raw, out string? error)
    {
        var texts = new Dictionary<string, string>();
        error = null;
        foreach (var language in Languages.All)
        {
            string? value = null;
            raw?.TryGetValue(language, out value);
            var clean = ConversationEndpoints.Clean(value, MaxTextLength);
            if (clean is null)
            {
                error = value?.Trim().Length > MaxTextLength ? "text_too_long" : "text_required";
                return null;
            }
            texts[language] = clean;
        }
        return texts;
    }

    // Names, not numbers: "Early", "early" and "InPerson" are fine, "1" is not.
    private static bool TryParse<T>(string? raw, out T value) where T : struct, Enum =>
        Enum.TryParse(raw, ignoreCase: true, out value) && raw is not null && char.IsLetter(raw[0])
            && Enum.IsDefined(value);

    private static string Wire(Enum value)
    {
        var name = value.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    private static async Task<T?> ReadBody<T>(HttpContext http) where T : class
    {
        try { return http.Request.HasJsonContentType() ? await http.Request.ReadFromJsonAsync<T>() : null; }
        catch (System.Text.Json.JsonException) { return null; }
        catch (BadHttpRequestException ex) when (ex.StatusCode != StatusCodes.Status413PayloadTooLarge) { return null; }
    }

    private static IResult Conflict(string error) => Results.Conflict(new { error });

    private static IResult Invalid(string error = "invalid_request") => Results.BadRequest(new { error });

    private static IResult Refused(string error) => Results.Json(new { error }, statusCode: StatusCodes.Status403Forbidden);

    private static string? Ip(HttpContext http) => http.Connection.RemoteIpAddress?.ToString();
}

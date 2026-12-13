using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using IdeaDiscovery.Api.Auth;
using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Projects;
using IdeaDiscovery.Api.Lead;
using IdeaDiscovery.Api.Outputs;
using IdeaDiscovery.Api.Translations;
using Microsoft.EntityFrameworkCore;
using static IdeaDiscovery.Api.Data.SqliteRetry;

namespace IdeaDiscovery.Api.Conversations;

// A project's conversations and their messages. Every route first asks
// ProjectAccess for the project, then scopes every query by that project's id
// and the conversation's own ProjectId. Every Message row is visible to every
// member: drafts and private notes never live in this table.
public static partial class ConversationEndpoints
{
    public const string PostRateLimit = "post-message";
    public const int MaxTextLength = 4000;
    // Far above 4000 characters in any script, far below anything worth buffering.
    public const long MaxBodyBytes = 64 * 1024;

    private sealed record MessageRequest(string? Text, Guid? AnswersOption);

    public static void MapConversations(this IEndpointRouteBuilder app)
    {
        app.MapGet("/projects/{projectId:guid}/conversations", async (
            Guid projectId, HttpContext http, AppDbContext db) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            var rows = await db.Conversations.AsNoTracking()
                .Where(c => c.ProjectId == project.Id).OrderBy(c => c.Number).ToListAsync();
            var isConsultant = ProjectAccess.IsConsultant(http.User);
            // Only each guide's topic: the questions are Burak's and never leave his own route.
            var guides = await ApprovedOutputs.GuidesAsync(db, project.Id);
            return Results.Ok(rows.Select(c => isConsultant
                ? DescribeForConsultant(c, guides.GetValueOrDefault(c.Number)?.Topic)
                : Describe(c, guides.GetValueOrDefault(c.Number)?.Topic)));
        });

        // The number is parsed after the access check, so an unknown project is
        // 404 whatever the number says.
        app.MapGet("/projects/{projectId:guid}/conversations/{number}/messages", async (
            Guid projectId, string number, string? after, HttpContext http, AppDbContext db, TimeProvider clock) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            if (!int.TryParse(number, out var n)) return Results.NotFound();
            var conversation = await db.Conversations.AsNoTracking()
                .Where(c => c.ProjectId == project.Id && c.Number == n).SingleOrDefaultAsync();
            if (conversation is null) return Results.NotFound();

            var afterSequence = 0;
            DateTimeOffset? afterTime = null;
            Anchor? expected = null;
            if (after is not null && !TryParseCursor(after, conversation.Number, out afterSequence, out afterTime, out expected))
                return Results.BadRequest(new { error = "invalid_cursor" });

            // Taken before the reads, so a translation stored while they run is still seen next time.
            var readAt = clock.GetUtcNow();
            var reader = await ReaderLanguage(db, http.User);
            var messages = await ReadMessages(db, project.Id, conversation.Id, afterSequence, null, reader);
            // Check after reading the new messages, so a deletion during that read cannot be
            // hidden by advancing the cursor past it. A changed history needs a full replacement.
            var previous = afterSequence == 0 ? new Anchor(Guid.Empty, 0)
                : await ReadAnchor(db, project.Id, conversation.Id, afterSequence);
            var reset = previous is null || (expected is not null && previous != expected);
            if (reset)
            {
                afterTime = null;
                afterSequence = 0;
                previous = new Anchor(Guid.Empty, 0);
                messages = await ReadMessages(db, project.Id, conversation.Id, 0, null, reader);
            }
            // Translations arrive after their message was read: the messages the reader already has
            // that gained a translation (or a corrected language) since a moment before the last read.
            var updated = afterTime is { } since
                ? await ReadMessages(db, project.Id, conversation.Id, 0, null, reader,
                    upToSequence: afterSequence, changedSince: since.UtcDateTime.AddSeconds(-UpdatedWindowSeconds))
                : [];
            var last = messages.Count == 0 ? afterSequence : messages[^1].Sequence;
            var anchor = messages.Count == 0 ? previous! : new Anchor(messages[^1].Id, previous!.Count + messages.Count);
            return Results.Ok(new
            {
                messages = messages.Select(m => m.Body),
                updated = updated.Select(m => m.Body),
                reset,
                cursor = Cursor(conversation.Number, last, readAt, anchor),
            });
        });

        // The message goes to the conversation the writer was looking at, never to
        // "whatever is active now": Burak may have finished it and started the next
        // one while the writer was typing.
        app.MapPost("/projects/{projectId:guid}/conversations/{number}/messages", async (
            Guid projectId, string number, HttpContext http, AppDbContext db, TimeProvider clock,
            LeadDraftCreator lead, TranslationQueue translations) =>
        {
            // Refused before the body is read. The request-size metadata below
            // enforces it for bodies with no declared length.
            if (http.Request.ContentLength > MaxBodyBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            if (!int.TryParse(number, out var n)) return Results.NotFound();
            var conversationId = await db.Conversations.Where(c => c.ProjectId == project.Id && c.Number == n)
                .Select(c => (Guid?)c.Id).SingleOrDefaultAsync();
            if (conversationId is null) return Results.NotFound();
            var body = await ReadBody(http);
            var text = Clean(body?.Text);
            if (text is null) return Invalid();
            // An answer links to an option of a question in this conversation of this project; any other
            // option (another conversation or project, or none at all) is refused alike.
            var answersOption = body!.AnswersOption;
            if (answersOption is not null && !await db.QuestionOptions.AnyAsync(o => o.Id == answersOption
                    && db.Questions.Any(q => q.Id == o.QuestionId && q.ProjectId == project.Id && q.ConversationId == conversationId)))
                return Invalid();

            var author = SessionValidation.UserId(http.User)!.Value;
            var language = Languages.Resolve(
                await db.Users.Where(u => u.Id == author).Select(u => u.UiLanguage).SingleAsync());
            var isConsultant = ProjectAccess.IsConsultant(http.User);
            var id = Guid.NewGuid();
            var now = clock.GetUtcNow().UtcDateTime;
            var personKind = MessageAuthorKind.Person.ToString();

            // One statement finds the named conversation if it is still Active, numbers the message
            // and inserts it, so a finish at the same moment either comes first
            // (no row, 409) or after (the message was already stored).
            var inserted = await Retrying(() => db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "Messages" ("Id", "ConversationId", "AuthorKind", "AuthorId", "Text", "Language", "CreatedAt", "AnswersOptionId", "Sequence")
                SELECT {id}, c."Id", {personKind}, {author}, {text}, {language}, {now}, {answersOption},
                       COALESCE((SELECT MAX(m."Sequence") FROM "Messages" m WHERE m."ConversationId" = c."Id"), 0) + 1
                FROM "Conversations" c
                WHERE c."ProjectId" = {project.Id} AND c."Number" = {n} AND c."State" = 'Active'
                  AND ({isConsultant} OR EXISTS (
                      SELECT 1 FROM "ProjectMembers" pm WHERE pm."ProjectId" = {project.Id} AND pm."UserId" = {author}))
                """));
            if (inserted == 0)
            {
                // Removed after the access check: refuse like any non-member.
                var stillMember = isConsultant || await db.ProjectMembers
                    .AnyAsync(m => m.ProjectId == project.Id && m.UserId == author);
                return stillMember ? Results.Conflict(new { error = "no_active_conversation" }) : Results.NotFound();
            }

            var message = (await ReadMessages(db, project.Id, null, 0, id, language)).Single();
            translations.Wake();
            // The message is stored and answered whatever happens next: the Lead's draft is a
            // separate step that never throws.
            await lead.AfterMessageAsync(db, project.Id, n, id, text, isConsultant);
            return Results.Created($"/projects/{project.Id}/conversations/{n}/messages/{id}", message.Body);
        }).RequireRateLimiting(PostRateLimit)
          .WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes));

        var consultant = app.MapGroup("/consultant").RequireAuthorization(SessionValidation.ConsultantPolicy);

        consultant.MapPost("/projects/{projectId:guid}/conversations/active/finish", async (
            Guid projectId, HttpContext http, AppDbContext db, TimeProvider clock) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            var active = await db.Conversations.AsNoTracking()
                .Where(c => c.ProjectId == project.Id && c.State == ConversationState.Active)
                .Select(c => c.Id).SingleOrDefaultAsync();
            if (active == Guid.Empty) return Conflict("no_active_conversation");

            var actor = SessionValidation.UserId(http.User)!.Value;
            var now = clock.GetUtcNow().UtcDateTime;
            return await Retrying(async () =>
            {
                db.ChangeTracker.Clear(); // a retry must not add the audit row twice
                await using var tx = await db.Database.BeginTransactionAsync();
                // Only the row that is still Active changes, so two finishes cannot both win.
                var changed = await db.Conversations
                    .Where(c => c.Id == active && c.ProjectId == project.Id && c.State == ConversationState.Active)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(c => c.State, ConversationState.Finished)
                        .SetProperty(c => c.FinishedAt, (DateTime?)now)
                        .SetProperty(c => c.FinishedById, (Guid?)actor));
                if (changed == 0) return Conflict("no_active_conversation");
                await LeadDraftCreator.CloseOpenAsync(db, project.Id, active, now);
                AuditLog.Add(db, clock, "conversation_finished", actor, Ip(http), project.Id, $"conversation:{active}");
                await db.SaveChangesAsync();
                await tx.CommitAsync();
                return Results.NoContent();
            });
        });

        consultant.MapPost("/projects/{projectId:guid}/conversations", async (
            Guid projectId, HttpContext http, AppDbContext db, TimeProvider clock) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            if (await db.Conversations.AnyAsync(c => c.ProjectId == project.Id && c.State == ConversationState.Active))
                return Conflict("conversation_active");

            var actor = SessionValidation.UserId(http.User)!.Value;
            var highest = await db.Conversations.Where(c => c.ProjectId == project.Id)
                .Select(c => (int?)c.Number).MaxAsync() ?? 0;
            var conversation = new Conversation
            {
                Id = Guid.NewGuid(), ProjectId = project.Id, Number = highest + 1,
                State = ConversationState.Active, StartedAt = clock.GetUtcNow().UtcDateTime, StartedById = actor,
            };
            db.Conversations.Add(conversation);
            AuditLog.Add(db, clock, "conversation_started", actor, Ip(http), project.Id, $"conversation:{conversation.Id}");
            try
            {
                await Retrying(async () => { await db.SaveChangesAsync(); return 0; });
            }
            catch (DbUpdateException ex) when (IsUniqueViolation(ex))
            {
                // A parallel start won: the unique indexes allow one Active conversation and one number.
                return Conflict("conversation_active");
            }
            var guide = (await ApprovedOutputs.GuidesAsync(db, project.Id)).GetValueOrDefault(conversation.Number);
            return Results.Created($"/projects/{project.Id}/conversations", DescribeForConsultant(conversation, guide?.Topic));
        });

        consultant.MapPost("/projects/{projectId:guid}/conversations/{number}/stage", async (
            Guid projectId, string number, HttpContext http, AppDbContext db, TimeProvider clock) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            if (!int.TryParse(number, out var n)) return Results.NotFound();
            var id = await db.Conversations.AsNoTracking()
                .Where(c => c.ProjectId == project.Id && c.Number == n).Select(c => c.Id).SingleOrDefaultAsync();
            if (id == Guid.Empty) return Results.NotFound();
            if (await ReadStage(http) is not { } stage) return Invalid();

            var actor = SessionValidation.UserId(http.User)!.Value;
            return await Retrying(async () =>
            {
                db.ChangeTracker.Clear(); // a retry must not add the audit row twice
                await using var tx = await db.Database.BeginTransactionAsync();
                var current = await db.Conversations.AsNoTracking()
                    .Where(c => c.Id == id && c.ProjectId == project.Id)
                    .Select(c => new { c.State, c.Stage }).SingleAsync();
                if (current.State != ConversationState.Active) return Conflict("conversation_not_active");
                if (current.Stage == stage) return Results.NoContent();
                var changed = await db.Conversations
                    .Where(c => c.Id == id && c.ProjectId == project.Id && c.State == ConversationState.Active)
                    .ExecuteUpdateAsync(s => s.SetProperty(c => c.Stage, stage));
                if (changed == 0) return Conflict("conversation_not_active");
                AuditLog.Add(db, clock, "conversation_stage_changed", actor, Ip(http), project.Id,
                    $"conversation:{id} {Wire(current.Stage)} -> {Wire(stage)}");
                await db.SaveChangesAsync();
                await tx.CommitAsync();
                return Results.NoContent();
            });
        });
    }

    // What every member reads: owners learn only whether the assistant is paused.
    private static object Describe(Conversation c, Dictionary<string, string>? topic) => new
    {
        number = c.Number,
        state = c.State.ToString().ToLowerInvariant(),
        startedAt = c.StartedAt,
        finishedAt = c.FinishedAt,
        aiPaused = c.AiMode == AiMode.Off,
        stage = Wire(c.Stage),
        topic,
    };

    // Burak also reads the mode itself; owners' objects never have the property.
    private static object DescribeForConsultant(Conversation c, Dictionary<string, string>? topic) => new
    {
        number = c.Number,
        state = c.State.ToString().ToLowerInvariant(),
        startedAt = c.StartedAt,
        finishedAt = c.FinishedAt,
        aiPaused = c.AiMode == AiMode.Off,
        aiMode = c.AiMode.ToString().ToLowerInvariant(),
        stage = Wire(c.Stage),
        topic,
        stayHighLevel = c.StayHighLevel,
    };

    private sealed record StageRequest(string? Stage);

    private static string Wire(ConversationStage stage) =>
        System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(stage.ToString());

    private static async Task<ConversationStage?> ReadStage(HttpContext http)
    {
        try
        {
            if (!http.Request.HasJsonContentType()) return null;
            var wanted = (await http.Request.ReadFromJsonAsync<StageRequest>())?.Stage;
            return Enum.GetValues<ConversationStage>().Cast<ConversationStage?>()
                .FirstOrDefault(stage => Wire(stage!.Value) == wanted);
        }
        catch (System.Text.Json.JsonException) { return null; }
        catch (BadHttpRequestException) { return null; }
    }

    internal sealed record Row(Guid Id, int Sequence, object Body);

    // The signed-in person's language, which picks the translation they are shown.
    internal static async Task<string> ReaderLanguage(AppDbContext db, System.Security.Claims.ClaimsPrincipal user)
    {
        var id = SessionValidation.UserId(user)!.Value;
        return Languages.Resolve(await db.Users.AsNoTracking().Where(u => u.Id == id)
            .Select(u => u.UiLanguage).SingleOrDefaultAsync());
    }

    // Messages oldest first, by sequence. Either a whole conversation after a
    // sequence, or one message by id; both are scoped to the project. The
    // author's role is read from their membership in this project now.
    // `translation` is the stored translation into the reader's language, only when the
    // message is not already in it. With `changedSince`, only messages (up to a sequence)
    // that have a translation row written since then.
    internal static async Task<List<Row>> ReadMessages(
        AppDbContext db, Guid projectId, Guid? conversationId, int after, Guid? messageId, string readerLanguage,
        int? upToSequence = null, DateTime? changedSince = null)
    {
        var rows = await QueryMessages(db, projectId, conversationId, after, messageId, null, readerLanguage, upToSequence, changedSince);
        var questions = await ReadQuestions(db, projectId, rows.Where(r => r.AuthorKind == MessageAuthorKind.Assistant)
            .Select(r => r.Id).ToList());
        // The assistant has no author: no id, name or role, and it never "left".
        return rows.Select(r =>
        {
            var body = new Dictionary<string, object?>
            {
                ["id"] = r.Id,
                ["authorKind"] = r.AuthorKind.ToString().ToLowerInvariant(),
                ["authorId"] = r.AuthorId,
                ["authorName"] = r.DisplayName,
                ["authorRole"] = r.Role?.ToString().ToLowerInvariant(),
                ["authorLeft"] = r.AuthorKind == MessageAuthorKind.Person && r.Role is null,
                ["text"] = r.Text,
                ["language"] = r.Language,
                // Null until the translation arrives, and when the message is already in the reader's language.
                ["translation"] = r.Language == readerLanguage ? null : r.Translation,
                ["createdAt"] = r.CreatedAt,
            };
            // Only a question carries `question`, and only an answer `answersOption`.
            if (questions.TryGetValue(r.Id, out var question)) body["question"] = question;
            if (r.AnswersOptionId is { } answers) body["answersOption"] = answers;
            return new Row(r.Id, r.Sequence, body);
        }).ToList();
    }

    // The multiple-choice questions among these assistant messages (scoped to the project): the
    // options in order, and each person's newest answer, oldest first. No counts.
    private static async Task<Dictionary<Guid, object>> ReadQuestions(
        AppDbContext db, Guid projectId, IReadOnlyCollection<Guid> messageIds)
    {
        var result = new Dictionary<Guid, object>();
        if (messageIds.Count == 0) return result;
        var questions = await db.Questions.AsNoTracking()
            .Where(q => q.ProjectId == projectId && messageIds.Contains(q.MessageId))
            .Select(q => new { q.Id, q.MessageId }).ToListAsync();
        if (questions.Count == 0) return result;
        var questionIds = questions.Select(q => q.Id).ToList();
        var options = await db.QuestionOptions.AsNoTracking().Where(o => questionIds.Contains(o.QuestionId))
            .OrderBy(o => o.Position).ToListAsync();
        var answered = await (
            from m in db.Messages.AsNoTracking()
            join o in db.QuestionOptions on m.AnswersOptionId equals (Guid?)o.Id
            join u in db.Users on m.AuthorId equals (Guid?)u.Id
            where questionIds.Contains(o.QuestionId) && m.AuthorKind == MessageAuthorKind.Person
            orderby m.Sequence
            select new { o.QuestionId, OptionId = o.Id, MessageId = m.Id, AuthorId = u.Id, AuthorName = u.DisplayName, m.Sequence }).ToListAsync();
        foreach (var q in questions)
            result[q.MessageId] = new
            {
                options = options.Where(o => o.QuestionId == q.Id).Select(o => new Dictionary<string, object?>
                {
                    ["id"] = o.Id,
                    ["kind"] = char.ToLowerInvariant(o.Kind.ToString()[0]) + o.Kind.ToString()[1..],
                    // The two options the app adds have no text: the client words them.
                    ["text"] = o.Kind == QuestionOptionKind.Given ? Languages.All.ToDictionary(code => code, code => o.Text(code)) : null,
                }.Where(pair => pair.Value is not null).ToDictionary(pair => pair.Key, pair => pair.Value)),
                // Each person's newest answer; ordered by that answer's place in the conversation.
                answers = answered.Where(a => a.QuestionId == q.Id).GroupBy(a => a.AuthorId)
                    .Select(g => g.Last()).OrderBy(a => a.Sequence).Select(a => new
                    {
                        authorId = a.AuthorId, authorName = a.AuthorName, optionId = a.OptionId, messageId = a.MessageId,
                    }).ToList(),
            };
        return result;
    }

    // One message as stored, with its author's name and role in this project now and the stored
    // translation into the reader's language (whatever the message's own language is).
    internal sealed record MessageData(
        Guid Id, Guid ConversationId, int ConversationNumber, MessageAuthorKind AuthorKind, Guid? AuthorId,
        string? DisplayName, MemberRole? Role, string Text, string Language, DateTime CreatedAt, int Sequence,
        string? Translation, Guid? AnswersOptionId);

    // The query behind every message read, scoped to the project. `messageIds` limits it to those messages.
    internal static async Task<List<MessageData>> QueryMessages(
        AppDbContext db, Guid projectId, Guid? conversationId, int after, Guid? messageId,
        IReadOnlyCollection<Guid>? messageIds, string readerLanguage, int? upToSequence = null, DateTime? changedSince = null)
    {
        return await (
            from m in db.Messages.AsNoTracking()
            join c in db.Conversations on m.ConversationId equals c.Id
            join u in db.Users on m.AuthorId equals (Guid?)u.Id into authors
            from author in authors.DefaultIfEmpty()
            join pm in db.ProjectMembers.Where(x => x.ProjectId == projectId) on m.AuthorId equals (Guid?)pm.UserId into members
            from member in members.DefaultIfEmpty()
            join t in db.MessageTranslations.Where(x => x.Language == readerLanguage && x.State == TranslationState.Done)
                on m.Id equals t.MessageId into translations
            from translation in translations.DefaultIfEmpty()
            where c.ProjectId == projectId
                && (conversationId == null || m.ConversationId == conversationId)
                && (messageId == null || m.Id == messageId)
                && (messageIds == null || messageIds.Contains(m.Id))
                && m.Sequence > after
                && (upToSequence == null || m.Sequence <= upToSequence)
                && (changedSince == null || db.MessageTranslations.Any(x => x.MessageId == m.Id && x.UpdatedAt >= changedSince)
                    // A question whose answers changed: a message answering one of its options was posted since.
                    || db.Questions.Any(q => q.MessageId == m.Id && db.Messages.Any(a => a.CreatedAt >= changedSince
                        && db.QuestionOptions.Any(o => o.Id == a.AnswersOptionId && o.QuestionId == q.Id))))
            orderby m.Sequence
            select new MessageData(
                m.Id, m.ConversationId, c.Number, m.AuthorKind, m.AuthorId, author == null ? null : author.DisplayName,
                member == null ? (MemberRole?)null : member.Role,
                m.Text, m.Language, m.CreatedAt, m.Sequence,
                translation == null ? null : translation.Text, m.AnswersOptionId)).ToListAsync();
    }

    // A deletion can leave a gap or let a new message take the last message's sequence.
    // Count detects a gap, and the id detects reuse even when the count is unchanged.
    private sealed record Anchor(Guid Id, int Count);

    private static Task<Anchor?> ReadAnchor(AppDbContext db, Guid projectId, Guid conversationId, int sequence)
    {
        var prefix = from m in db.Messages.AsNoTracking()
                     join c in db.Conversations on m.ConversationId equals c.Id
                     where c.ProjectId == projectId && c.Id == conversationId && m.Sequence <= sequence
                     select m;
        return prefix.Where(m => m.Sequence == sequence)
            .Select(m => new Anchor(m.Id, prefix.Count())).SingleOrDefaultAsync();
    }

    // Clients pass the cursor back unchanged. Older cursors without an anchor or time
    // still work. The time says when to look for newly arrived translations.
    private static string Cursor(int number, int sequence, DateTimeOffset readAt, Anchor anchor) =>
        $"{number}-{sequence}-{readAt.ToUnixTimeMilliseconds()}-{anchor.Count}-{anchor.Id:N}";

    // How far before the last read translations are looked for again: a duplicate is
    // harmless, a missed translation is not.
    private const int UpdatedWindowSeconds = 30;

    private static bool TryParseCursor(string cursor, int number, out int sequence, out DateTimeOffset? time, out Anchor? anchor)
    {
        sequence = 0;
        time = null;
        anchor = null;
        var match = CursorPattern().Match(cursor);
        if (!match.Success
            || int.Parse(match.Groups[1].Value) != number
            || !int.TryParse(match.Groups[2].Value, out sequence)) return false;
        if (match.Groups[3].Success)
            time = DateTimeOffset.FromUnixTimeMilliseconds(long.Parse(match.Groups[3].Value));
        if (match.Groups[4].Success)
            anchor = new Anchor(Guid.ParseExact(match.Groups[5].Value, "N"), int.Parse(match.Groups[4].Value));
        return true;
    }

    [GeneratedRegex(@"^([0-9]{1,9})-([0-9]{1,9})(?:-([0-9]{1,13})(?:-([0-9]{1,9})-([0-9a-f]{32}))?)?$")]
    private static partial Regex CursorPattern();

    // The trimmed text when it is 1 to 4000 characters (or `maxLength`) with no control
    // characters other than line breaks and tabs, otherwise null.
    internal static string? Clean(string? raw, int maxLength = MaxTextLength)
    {
        var text = raw?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > maxLength) return null;
        return text.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t')) ? null : text;
    }

    private static async Task<MessageRequest?> ReadBody(HttpContext http)
    {
        try { return http.Request.HasJsonContentType() ? await http.Request.ReadFromJsonAsync<MessageRequest>() : null; }
        catch (System.Text.Json.JsonException) { return null; }
        catch (BadHttpRequestException ex) when (ex.StatusCode != StatusCodes.Status413PayloadTooLarge) { return null; }
    }

    private static IResult Conflict(string error) => Results.Conflict(new { error });

    private static IResult Invalid() => Results.BadRequest(new { error = "invalid_request" });

    private static string? Ip(HttpContext http) => http.Connection.RemoteIpAddress?.ToString();
}

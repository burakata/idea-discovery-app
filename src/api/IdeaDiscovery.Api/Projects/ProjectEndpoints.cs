using IdeaDiscovery.Api.Auth;
using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Notifications;
using Microsoft.EntityFrameworkCore;

namespace IdeaDiscovery.Api.Projects;

// Projects and members. Reads go to any signed-in person, scoped by
// ProjectAccess; writes are Burak's and sit behind the Consultant policy.
public static class ProjectEndpoints
{
    public const int MaxTitleLength = 120;
    public const int MaxIntroLength = 2000;
    public const int MaxInstructionsLength = 4000;

    // InstructionsEn / InstructionsTr: left out = keep what the project has; empty = none.
    private sealed record ProjectRequest(
        string? TitleEn, string? TitleTr, string? IntroEn, string? IntroTr,
        string? InstructionsEn = null, string? InstructionsTr = null, bool? LeadMayConsult = null);
    private sealed record InstructionsView(string En, string Tr, int? Version);
    private sealed record LanguageRequest(string? Language);
    private sealed record NotificationsRequest(bool? Enabled);
    private sealed record AskToJoinView(bool Enabled, string? Link);
    private sealed record ProjectView(
        Guid Id, string TitleEn, string TitleTr, string IntroEn, string IntroTr, string Status, DateTime CreatedAt,
        string? ImageVersion, object Members,
        [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        AskToJoinView? AskToJoin,
        // Burak's reads only: no member's read, an owner's least of all, carries the instructions.
        [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        InstructionsView? Instructions,
        [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        bool? LeadMayConsult);

    public static void MapProjects(this IEndpointRouteBuilder app)
    {
        // Deny by default: the fallback policy needs a signed-in user.
        app.MapGet("/projects", async (HttpContext http, AppDbContext db) =>
        {
            var query = ProjectAccess.Visible(db, http.User).AsNoTracking();
            var projects = await query.OrderBy(p => p.CreatedAt).ThenBy(p => p.Id).ToListAsync();
            return Results.Ok(projects.Select(p => new
            {
                id = p.Id, titleEn = p.TitleEn, titleTr = p.TitleTr, status = p.Status, createdAt = p.CreatedAt,
            }));
        });

        app.MapGet("/projects/{projectId:guid}", async (Guid projectId, HttpContext http, AppDbContext db, AuthSettings settings) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            var withEmail = ProjectAccess.IsConsultant(http.User);
            // Whether asking to join is on is Burak's to see; owners get no such field.
            return Results.Ok(await Describe(db, project, withEmail, withEmail ? settings : null));
        });

        app.MapPut("/me/language", async (HttpContext http, AppDbContext db) =>
        {
            var body = await ReadBody<LanguageRequest>(http);
            if (!Languages.IsSupported(body?.Language)) return Invalid();
            var userId = SessionValidation.UserId(http.User)!.Value;
            var language = body.Language;
            await db.Users.Where(u => u.Id == userId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.UiLanguage, language));
            return Results.NoContent();
        });

        // The room calls this when a member opens it, which arms their next "something is waiting" email.
        // A POST, because no GET changes anything. A non-member is refused like any unknown project.
        app.MapPost("/projects/{projectId:guid}/opened", async (Guid projectId, HttpContext http, AppDbContext db, TimeProvider clock) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            await NotificationRules.RecordOpenAsync(db, SessionValidation.UserId(http.User)!.Value, project.Id, clock.GetUtcNow().UtcDateTime);
            return Results.NoContent();
        });

        // The one switch for "something is waiting for you" emails (R21). On by default.
        app.MapGet("/me/notifications", async (HttpContext http, AppDbContext db) =>
        {
            var userId = SessionValidation.UserId(http.User)!.Value;
            var enabled = await db.Users.Where(u => u.Id == userId).Select(u => u.EmailNotifications).SingleAsync();
            return Results.Ok(new { enabled });
        });

        app.MapPut("/me/notifications", async (HttpContext http, AppDbContext db) =>
        {
            var body = await ReadBody<NotificationsRequest>(http);
            if (body?.Enabled is not { } enabled) return Invalid();
            var userId = SessionValidation.UserId(http.User)!.Value;
            await db.Users.Where(u => u.Id == userId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.EmailNotifications, enabled));
            return Results.Ok(new { enabled });
        });

        var consultant = app.MapGroup("/consultant").RequireAuthorization(SessionValidation.ConsultantPolicy);

        consultant.MapPost("/projects", async (HttpContext http, AppDbContext db, TimeProvider clock) =>
        {
            var fields = Validate(await ReadBody<ProjectRequest>(http));
            if (fields is null) return Invalid();
            var actor = SessionValidation.UserId(http.User)!.Value;
            var now = clock.GetUtcNow().UtcDateTime;

            // One transaction: the project, Burak's membership and Conversation 1, or none of it.
            await using var tx = await db.Database.BeginTransactionAsync();
            var project = new Project
            {
                Id = Guid.NewGuid(),
                TitleEn = fields.TitleEn!, TitleTr = fields.TitleTr!,
                IntroEn = fields.IntroEn!, IntroTr = fields.IntroTr!,
                Status = "active",
                CreatedAt = now,
                CreatedById = actor,
                LeadMayConsult = fields.LeadMayConsult ?? false,
            };
            db.Projects.Add(project);
            var instructionsVersion = AddInstructionsVersion(db, project.Id, null, fields, actor, now);
            db.ProjectMembers.Add(new ProjectMember
            {
                Id = Guid.NewGuid(), ProjectId = project.Id, UserId = actor, Role = MemberRole.Consultant, JoinedAt = now,
            });
            db.Conversations.Add(new Conversation
            {
                Id = Guid.NewGuid(), ProjectId = project.Id, Number = 1, State = ConversationState.Active,
                StartedAt = now, StartedById = actor,
            });
            AuditLog.Add(db, clock, "project_created", actor, Ip(http), project.Id);
            if (instructionsVersion is not null)
                AuditLog.Add(db, clock, "project_instructions_changed", actor, Ip(http), project.Id, $"version:{instructionsVersion}");
            if (project.LeadMayConsult)
                AuditLog.Add(db, clock, "lead_consult_changed", actor, Ip(http), project.Id, "on");
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.Created($"/projects/{project.Id}", await Describe(db, project, true));
        });

        consultant.MapPut("/projects/{projectId:guid}", async (
            Guid projectId, HttpContext http, AppDbContext db, TimeProvider clock) =>
        {
            var fields = Validate(await ReadBody<ProjectRequest>(http));
            if (fields is null) return Invalid();
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();

            project.TitleEn = fields.TitleEn!; project.TitleTr = fields.TitleTr!;
            project.IntroEn = fields.IntroEn!; project.IntroTr = fields.IntroTr!;
            var actor = SessionValidation.UserId(http.User)!.Value;
            var current = await ProjectInstructions.CurrentAsync(db, project.Id);
            var instructionsVersion = AddInstructionsVersion(
                db, project.Id, current, fields, actor, clock.GetUtcNow().UtcDateTime);
            AuditLog.Add(db, clock, "project_edited", actor, Ip(http), project.Id);
            // Left out = keep; a real change is audited (the switch, never the text it affects).
            if (fields.LeadMayConsult is { } consult && consult != project.LeadMayConsult)
            {
                project.LeadMayConsult = consult;
                AuditLog.Add(db, clock, "lead_consult_changed", actor, Ip(http), project.Id, consult ? "on" : "off");
            }
            if (instructionsVersion is not null)
                AuditLog.Add(db, clock, "project_instructions_changed", actor, Ip(http), project.Id, $"version:{instructionsVersion}");
            await db.SaveChangesAsync();
            return Results.Ok(await Describe(db, project, true));
        });

        consultant.MapPost("/projects/{projectId:guid}/members/{userId:guid}/remove", async (
            Guid projectId, Guid userId, HttpContext http, AppDbContext db, TimeProvider clock) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();

            var target = await (from m in db.ProjectMembers
                                join u in db.Users on m.UserId equals u.Id
                                where m.ProjectId == project.Id && m.UserId == userId
                                select new { u.Email, u.IsConsultant }).SingleOrDefaultAsync();
            if (target is null) return Results.NotFound();
            // Burak is never removed, by role or by flag.
            if (target.IsConsultant) return Results.Conflict(new { error = "cannot_remove_consultant" });

            var now = clock.GetUtcNow().UtcDateTime;
            var email = target.Email is null ? null : Emails.Normalise(target.Email);
            var pid = project.Id;

            await using var tx = await db.Database.BeginTransactionAsync();
            await db.ProjectMembers.Where(m => m.ProjectId == pid && m.UserId == userId).ExecuteDeleteAsync();
            await db.UserSessions.Where(s => s.UserId == userId && s.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, (DateTime?)now));

            // Their open invitations to this project, by the address.
            var invitationIds = await db.Invitations
                .Where(i => i.ProjectId == pid && i.RevokedAt == null && i.AcceptedAt == null
                    && email != null && i.Email == email)
                .Select(i => i.Id).ToListAsync();
            await db.Invitations.Where(i => invitationIds.Contains(i.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, (DateTime?)now));
            await db.SignInTokens
                .Where(t => t.InvitationId != null && invitationIds.Contains(t.InvitationId.Value)
                    && t.UsedAt == null && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, (DateTime?)now));

            // Sign-in links already sent to them stop working too.
            await db.SignInTokens
                .Where(t => t.Purpose == TokenPurpose.SignIn && t.UserId == userId
                    && t.UsedAt == null && t.RevokedAt == null && t.ExpiresAt > now)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, (DateTime?)now));

            AuditLog.Add(db, clock, "member_removed", SessionValidation.UserId(http.User), Ip(http), pid, $"user:{userId}");
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.NoContent();
        });
    }

    private static async Task<object> Describe(AppDbContext db, Project project, bool withEmail, AuthSettings? askToJoinFor = null)
    {
        var rows = await (from m in db.ProjectMembers
                          join u in db.Users on m.UserId equals u.Id
                          where m.ProjectId == project.Id
                          select new { u.Id, u.DisplayName, u.Email, m.Role, m.JoinedAt }).ToListAsync();
        var members = rows
            .OrderBy(r => r.Role == MemberRole.Consultant ? 0 : 1).ThenBy(r => r.JoinedAt).ThenBy(r => r.Id)
            .Select(r => withEmail
                ? (object)new { userId = r.Id, displayName = r.DisplayName, role = Role(r.Role), email = r.Email }
                : new { userId = r.Id, displayName = r.DisplayName, role = Role(r.Role) })
            .ToList();
        // One shape for everyone; Burak's reads add `askToJoin`, and nobody else's carries the field.
        var askToJoin = askToJoinFor is null
            ? null
            : new AskToJoinView(
                project.AskToJoinEnabled,
                // A switched-off link takes no requests, so none is offered.
                project.AskToJoinEnabled && project.JoinCode is not null
                    ? ConsultantEndpoints.JoinLink(askToJoinFor, project.JoinCode)
                    : null);
        // Only the version is read, never the image bytes.
        var imageVersion = await db.ProjectImages.AsNoTracking()
            .Where(i => i.ProjectId == project.Id).Select(i => i.Version).SingleOrDefaultAsync();
        InstructionsView? instructions = null;
        if (withEmail)
        {
            var current = await ProjectInstructions.CurrentAsync(db, project.Id);
            instructions = new InstructionsView(current?.TextEn ?? "", current?.TextTr ?? "", current?.Number);
        }
        return new ProjectView(
            project.Id, project.TitleEn, project.TitleTr, project.IntroEn, project.IntroTr,
            project.Status, project.CreatedAt, imageVersion, members, askToJoin, instructions,
            withEmail ? project.LeadMayConsult : null);
    }

    // Adds the next version when the saved text differs from the current one; returns its number,
    // or null when nothing changed. A language left out of the request keeps its current text.
    private static int? AddInstructionsVersion(
        AppDbContext db, Guid projectId, ProjectInstructionVersion? current, ProjectRequest fields, Guid actor, DateTime now)
    {
        var en = fields.InstructionsEn ?? current?.TextEn ?? "";
        var tr = fields.InstructionsTr ?? current?.TextTr ?? "";
        if (en == (current?.TextEn ?? "") && tr == (current?.TextTr ?? "")) return null;
        var number = (current?.Number ?? 0) + 1;
        db.ProjectInstructionVersions.Add(new ProjectInstructionVersion
        {
            Id = Guid.NewGuid(), ProjectId = projectId, Number = number,
            TextEn = en, TextTr = tr, CreatedAt = now, CreatedById = actor,
        });
        return number;
    }

    private static string Role(MemberRole role) => role.ToString().ToLowerInvariant();

    // Trimmed copies when every field passes, otherwise null.
    private static ProjectRequest? Validate(ProjectRequest? body)
    {
        if (body is null) return null;
        var titleEn = Clean(body.TitleEn, MaxTitleLength, false);
        var titleTr = Clean(body.TitleTr, MaxTitleLength, false);
        var introEn = Clean(body.IntroEn, MaxIntroLength, true);
        var introTr = Clean(body.IntroTr, MaxIntroLength, true);
        var instructionsEn = CleanOptional(body.InstructionsEn, MaxInstructionsLength);
        var instructionsTr = CleanOptional(body.InstructionsTr, MaxInstructionsLength);
        return titleEn is null || titleTr is null || introEn is null || introTr is null
            || instructionsEn is null || instructionsTr is null
            ? null
            : new ProjectRequest(titleEn, titleTr, introEn, introTr,
                body.InstructionsEn is null ? null : instructionsEn, body.InstructionsTr is null ? null : instructionsTr, body.LeadMayConsult);
    }

    // Free text with line breaks; empty is allowed. Null when too long or with control characters.
    // A text left out comes back as empty, so the caller keeps what it checks apart from the request.
    private static string? CleanOptional(string? raw, int max)
    {
        var text = raw?.Trim() ?? "";
        if (text.Length > max) return null;
        return text.Any(c => char.IsControl(c) && c != '\n' && c != '\r') ? null : text;
    }

    // Control characters are refused, except line breaks where allowed.
    private static string? Clean(string? raw, int max, bool allowLineBreaks)
    {
        var text = raw?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > max) return null;
        return text.Any(c => char.IsControl(c) && !(allowLineBreaks && (c == '\n' || c == '\r'))) ? null : text;
    }

    private static async Task<T?> ReadBody<T>(HttpContext http) where T : class
    {
        try { return http.Request.HasJsonContentType() ? await http.Request.ReadFromJsonAsync<T>() : null; }
        catch (System.Text.Json.JsonException) { return null; }
        catch (BadHttpRequestException) { return null; }
    }

    private static IResult Invalid() => Results.BadRequest(new { error = "invalid_request" });

    private static string? Ip(HttpContext http) => http.Connection.RemoteIpAddress?.ToString();
}

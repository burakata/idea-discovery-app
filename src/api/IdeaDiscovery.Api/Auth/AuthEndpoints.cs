using System.Text.Json;
using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Mail;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace IdeaDiscovery.Api.Auth;

public static class AuthEndpoints
{
    public const string RedeemRateLimit = "redeem";
    public const string RequestLinkRateLimit = "request-link";
    internal const int MaxDeviceLength = 200;
    internal const int MaxEmailLength = 254;

    private sealed record RedeemRequest(string? Token, string? Email, string? Code);
    private sealed record RequestLinkRequest(string? Email, string? Destination);

    public static void MapAuth(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/auth");

        // Anonymous on purpose: a person without a session needs the token to
        // send the one POST that signs them in.
        auth.MapGet("/csrf", (HttpContext http, IAntiforgery antiforgery) =>
            Results.Ok(new { token = antiforgery.GetAndStoreTokens(http).RequestToken }))
            .AllowAnonymous();

        auth.MapPost("/redeem", RedeemAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RedeemRateLimit);

        // Anonymous on purpose: the person asking has no session yet.
        auth.MapPost("/request-link", RequestLinkAsync)
            .AllowAnonymous()
            .RequireRateLimiting(RequestLinkRateLimit);

        auth.MapPost("/sign-out", SignOutAsync);
        auth.MapGet("/me", MeAsync);
    }

    // Every failure looks the same, so a response never says whether a link
    // was used, expired, revoked or never existed.
    private static IResult LinkNotValid() => Results.Text("{\"error\":\"link_not_valid\"}", "application/json", statusCode: 400);

    // The same empty 202 for every email and every body, so the answer never says
    // whether an email is known. The request touches no database: it only checks
    // the shape and queues the work, which the email dispatcher does afterwards.
    private static async Task<IResult> RequestLinkAsync(
        HttpContext http, EmailQueue queue, ILogger<SignInLinks> log)
    {
        var accepted = Results.Accepted();

        RequestLinkRequest? request = null;
        try { if (http.Request.HasJsonContentType()) request = await http.Request.ReadFromJsonAsync<RequestLinkRequest>(); }
        catch (JsonException) { }
        catch (BadHttpRequestException) { }
        if (request is null || ValidEmail(request.Email) is not { } email) return accepted;

        var destination = SignInDestination.Parse(request.Destination);
        if (!queue.Enqueue(new SignInLinkRequest(email, http.Connection.RemoteIpAddress?.ToString(), destination)))
            log.LogWarning("The sign-in link queue is full, so a request was dropped.");
        return accepted;
    }

    private static string? ValidEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email) || email.Length > MaxEmailLength) return null;
        email = Emails.Normalise(email);
        return LooksLikeEmail(email) ? email : null;
    }

    // Cheap shape check: one "@" with something on both sides, and no spaces.
    internal static bool LooksLikeEmail(string email)
    {
        var at = email.IndexOf('@');
        return at > 0 && at == email.LastIndexOf('@') && at < email.Length - 1
            && !email.Any(c => char.IsWhiteSpace(c) || char.IsControl(c));
    }

    private static async Task<IResult> RedeemAsync(
        HttpContext http, AppDbContext db, TokenHasher hasher, TimeProvider clock, ILogger<SignInLinks> log)
    {
        var ip = http.Connection.RemoteIpAddress?.ToString();

        RedeemRequest? request = null;
        // A body that is not JSON fails like every other bad link, not with a 500.
        try { if (http.Request.HasJsonContentType()) request = await http.Request.ReadFromJsonAsync<RedeemRequest>(); }
        catch (JsonException) { }
        catch (BadHttpRequestException) { }

        UserSession? session = null;
        var recorded = false; // a wrong code writes its own audit entry
        if (request is not null)
        {
            try { (session, recorded) = await TryRedeemAsync(db, hasher, clock, request, http, ip); }
            catch (Exception ex) when (ex is DbUpdateException or SqliteException)
            {
                // Typically the loser of two parallel uses of one link.
                log.LogWarning("A link could not be redeemed ({Error}).", ex.GetType().Name);
            }
        }

        if (session is null)
        {
            if (!recorded)
            {
                db.ChangeTracker.Clear();
                AuditLog.Add(db, clock, "sign_in_failed", null, ip);
                await db.SaveChangesAsync();
            }
            return LinkNotValid();
        }

        await SignInWithSessionAsync(http, session);
        return Results.Ok(await ReadMeAsync(db, session.UserId));
    }

    // Shared with the join claim: one place makes a session row and its cookie.
    // The row is added to the context; the caller saves it.
    internal static UserSession NewSession(AppDbContext db, DateTime now, Guid userId, HttpContext http, string? ip)
    {
        var userAgent = http.Request.Headers.UserAgent.ToString();
        var session = new UserSession
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            CreatedAt = now,
            ExpiresAt = now + SessionValidation.SessionLifetime,
            LastSeenAt = now,
            Device = userAgent.Length > MaxDeviceLength ? userAgent[..MaxDeviceLength] : userAgent,
            IpAddress = ip,
        };
        db.UserSessions.Add(session);
        return session;
    }

    internal static Task SignInWithSessionAsync(HttpContext http, UserSession session) =>
        http.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            SessionValidation.NewPrincipal(session.UserId, session.Id),
            new AuthenticationProperties
            {
                IsPersistent = true,
                AllowRefresh = false,
                ExpiresUtc = new DateTimeOffset(session.ExpiresAt, TimeSpan.Zero),
            });

    // Both credentials spend the same row. Only a wrong code commits a change
    // without also creating a session: its count and audit entry, together, so it
    // costs one commit, as an address nobody has does.
    private static async Task<(UserSession? Session, bool Recorded)> TryRedeemAsync(
        AppDbContext db, TokenHasher hasher, TimeProvider clock, RedeemRequest request, HttpContext http, string? ip)
    {
        var byLink = request is { Email: null, Code: null } && TokenHasher.LooksLikeToken(request.Token);
        var email = ValidEmail(request.Email);
        if (!byLink && (request.Token != null || email is null
            || request.Code is not { Length: 6 } || !request.Code.All(char.IsAsciiDigit))) return default;

        await using var tx = await db.Database.BeginTransactionAsync();
        var now = clock.GetUtcNow().UtcDateTime;
        var available = db.SignInTokens.Where(t => t.UsedAt == null && t.RevokedAt == null && t.ExpiresAt > now);
        if (byLink)
        {
            var hash = hasher.Hash(request.Token!);
            available = available.Where(t => t.TokenHash == hash);
        }
        else
        {
            var since = now - SignInLinks.CodeLifetime;
            available = available.Where(t => t.Purpose == TokenPurpose.SignIn && t.CodeHash != null
                && t.CreatedAt > since && t.FailedCodeAttempts < SignInLinks.MaxCodeFailures
                && db.Users.Any(u => u.Id == t.UserId && u.Email != null && u.Email == email));
            var off = SignInLinks.OverDailyCodeLimit(db, now);
            available = available.Where(t => !off.Contains(t.UserId));
        }

        // Only one live code should exist; if two ever do, the newest counts.
        var row = await available.AsNoTracking().OrderByDescending(t => t.CreatedAt).FirstOrDefaultAsync();
        if (row is null) return default;
        if (!byLink && !hasher.MatchesCode(row.Id, request.Code!, row.CodeHash!))
        {
            await available.Where(t => t.Id == row.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.FailedCodeAttempts, t => t.FailedCodeAttempts + 1));
            AuditLog.Add(db, clock, "sign_in_failed", null, ip);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return (null, true);
        }

        // Recheck eligibility in the update itself, including the code's attempt limit.
        var spent = await available.Where(t => t.Id == row.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAt, (DateTime?)now));
        if (spent != 1) return default;

        User? user;
        Guid? projectId = null;
        string? details = null;
        if (row.Purpose == TokenPurpose.SignIn)
        {
            user = await db.Users.SingleOrDefaultAsync(u => u.Id == row.UserId);
            if (user is null) return default;
        }
        else
        {
            var invitation = await db.Invitations.AsNoTracking().SingleOrDefaultAsync(i => i.Id == row.InvitationId);
            if (invitation is null || invitation.RevokedAt is not null || invitation.AcceptedAt is not null
                || invitation.ExpiresAt <= now)
                return default;

            user = await db.Users.SingleOrDefaultAsync(u => u.Email != null && u.Email == invitation.Email);
            // An invitation must never sign anyone in as the consultant. Nothing
            // has been committed, so leaving here rolls the spent token back.
            if (user is { IsConsultant: true }) return default;
            if (user is null)
            {
                user = new User
                {
                    Id = Guid.NewGuid(),
                    Email = invitation.Email,
                    DisplayName = invitation.DisplayName,
                    UiLanguage = invitation.Language,
                    CreatedAt = now,
                };
                db.Users.Add(user);
            }
            if (!await db.ProjectMembers.AnyAsync(m => m.ProjectId == invitation.ProjectId && m.UserId == user.Id))
                db.ProjectMembers.Add(new ProjectMember
                {
                    Id = Guid.NewGuid(),
                    ProjectId = invitation.ProjectId,
                    UserId = user.Id,
                    Role = MemberRole.Owner,
                    JoinedAt = now,
                });

            // The person's other open invitations (same address) are accepted here
            // too, so no older link can sign into this account later.
            var others = await db.Invitations
                .Where(i => i.Id != invitation.Id && i.Email == invitation.Email
                    && i.AcceptedAt == null && i.RevokedAt == null && i.ExpiresAt > now)
                .ToListAsync();
            foreach (var other in others)
            {
                if (!await db.ProjectMembers.AnyAsync(m => m.ProjectId == other.ProjectId && m.UserId == user.Id))
                    db.ProjectMembers.Add(new ProjectMember
                    {
                        Id = Guid.NewGuid(), ProjectId = other.ProjectId, UserId = user.Id,
                        Role = MemberRole.Owner, JoinedAt = now,
                    });
                other.AcceptedAt = now;
                other.AcceptedUserId = user.Id;
                AuditLog.Add(db, clock, "member_added", user.Id, ip, other.ProjectId, $"invitation:{other.Id}");
            }
            var otherIds = others.Select(o => o.Id).ToList();
            await db.SignInTokens
                .Where(t => t.InvitationId != null && otherIds.Contains(t.InvitationId.Value)
                    && t.UsedAt == null && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, (DateTime?)now));
            await db.SaveChangesAsync();

            var accepted = await db.Invitations
                .Where(i => i.Id == invitation.Id && i.AcceptedAt == null && i.RevokedAt == null && i.ExpiresAt > now)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(i => i.AcceptedAt, (DateTime?)now)
                    .SetProperty(i => i.AcceptedUserId, (Guid?)user.Id));
            if (accepted != 1) return default;

            projectId = invitation.ProjectId;
            details = $"invitation:{invitation.Id}";
            AuditLog.Add(db, clock, "invitation_accepted", user.Id, ip, projectId, details);
        }

        var session = NewSession(db, now, user.Id, http, ip);
        AuditLog.Add(db, clock, "sign_in", user.Id, ip, projectId, $"session:{session.Id}");
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return (session, false);
    }

    private static async Task<IResult> SignOutAsync(HttpContext http, AppDbContext db, TimeProvider clock)
    {
        var userId = SessionValidation.UserId(http.User);
        var sessionId = SessionValidation.SessionId(http.User);
        var now = clock.GetUtcNow().UtcDateTime;
        await db.UserSessions
            .Where(s => s.Id == sessionId && s.UserId == userId && s.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, (DateTime?)now));
        AuditLog.Add(db, clock, "sign_out", userId, http.Connection.RemoteIpAddress?.ToString(), null, $"session:{sessionId}");
        await db.SaveChangesAsync();
        await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Results.NoContent();
    }

    private static async Task<IResult> MeAsync(HttpContext http, AppDbContext db)
    {
        var me = await ReadMeAsync(db, SessionValidation.UserId(http.User)!.Value);
        return me is null ? Results.Unauthorized() : Results.Ok(me);
    }

    internal static Task<object?> ReadMeAsync(AppDbContext db, Guid userId) =>
        db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => (object?)new { id = u.Id, displayName = u.DisplayName, email = u.Email, uiLanguage = u.UiLanguage, isConsultant = u.IsConsultant, emailNotifications = u.EmailNotifications })
            .SingleOrDefaultAsync();
}

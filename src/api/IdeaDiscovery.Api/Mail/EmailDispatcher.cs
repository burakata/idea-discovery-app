using IdeaDiscovery.Api.Auth;
using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Notifications;
using Microsoft.EntityFrameworkCore;

namespace IdeaDiscovery.Api.Mail;

// Handles email jobs one at a time, after the response: looks the person up,
// applies the per-email limit, issues the link and sends the email. Each job
// gets a fresh scope.
// One reader means parallel requests cannot slip past the limit. A failure is
// logged without the email address, link or token and never stops the service.
public sealed class EmailDispatcher(
    EmailQueue queue, IServiceScopeFactory scopes, IEmailSender sender, EmailTemplates templates, ILogger<EmailDispatcher> log) : BackgroundService
{
    private const int MaxLinkRequestsPerEmailPerHour = 3;

    private static string WithDestination(string link, string path) => link + "&next=" + Uri.EscapeDataString(path);

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        OpsLog.RunWorkerAsync(log, nameof(EmailDispatcher), () => RunAsync(stoppingToken));

    private async Task RunAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var job in queue.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await HandleAsync(job, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    // The type only: messages can hold the email body, and so the link.
                    log.LogWarning("An email job ({Job}) could not be handled ({Error}).", job.GetType().Name, ex.GetType().Name);
                }
                finally
                {
                    queue.Finished();
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    private Task HandleAsync(EmailJob job, CancellationToken cancellationToken) => job switch
    {
        SignInLinkRequest request => HandleAsync(request, cancellationToken),
        InvitationEmail invitation => HandleInvitationAsync(invitation, cancellationToken),
        AddedEmail added => HandleAddedAsync(added, cancellationToken),
        NotificationEmail notification => HandleNotificationAsync(notification, cancellationToken),
        _ => Task.CompletedTask,
    };

    // A new person's invitation, if it is still open when the worker gets to it.
    private async Task HandleInvitationAsync(InvitationEmail job, CancellationToken cancellationToken)
    {
        string to, subject;
        EmailBody body;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();
            var links = scope.ServiceProvider.GetRequiredService<SignInLinks>();
            var now = clock.GetUtcNow().UtcDateTime;

            var invitation = await db.Invitations.AsNoTracking()
                .Where(i => i.Id == job.InvitationId && i.AcceptedAt == null && i.RevokedAt == null && i.ExpiresAt > now)
                .SingleOrDefaultAsync(cancellationToken);
            if (invitation is null) return;
            // The account appeared since: its sign-in goes through the added email.
            if (await db.Users.AnyAsync(u => u.Email != null && u.Email == invitation.Email, cancellationToken)) return;
            var project = await db.Projects.AsNoTracking()
                .SingleOrDefaultAsync(p => p.Id == invitation.ProjectId, cancellationToken);
            var inviter = await db.Users.AsNoTracking()
                .SingleOrDefaultAsync(u => u.Id == invitation.CreatedById, cancellationToken);
            if (project is null || inviter is null) return;

            var link = await links.ForInvitationAsync(invitation.Id);
            (subject, body) = templates.RenderInvitation(
                invitation.Language, invitation.DisplayName, inviter.DisplayName, project.Title(invitation.Language),
                WithDestination(link, $"/projects/{project.Id}"));
            to = invitation.Email;
        }
        await SendAsync(OpsLog.Invitation, null, to, subject, body, cancellationToken);
    }

    // An existing account added to a project, if it is still a member.
    private async Task HandleAddedAsync(AddedEmail job, CancellationToken cancellationToken)
    {
        string to, subject;
        EmailBody body;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var links = scope.ServiceProvider.GetRequiredService<SignInLinks>();

            var row = await (from m in db.ProjectMembers
                             join u in db.Users on m.UserId equals u.Id
                             join p in db.Projects on m.ProjectId equals p.Id
                             where m.ProjectId == job.ProjectId && m.UserId == job.UserId && u.Email != null
                             select new { u.Email, u.DisplayName, u.UiLanguage, Project = p })
                .AsNoTracking().SingleOrDefaultAsync(cancellationToken);
            if (row is null) return;
            var inviter = await db.Users.AsNoTracking()
                .SingleOrDefaultAsync(u => u.Id == job.AddedById, cancellationToken);
            if (inviter is null) return;

            var link = await links.ForUserAsync(job.UserId);
            (subject, body) = templates.RenderAdded(
                row.UiLanguage, row.DisplayName, inviter.DisplayName, row.Project.Title(row.UiLanguage),
                WithDestination(link, $"/projects/{row.Project.Id}"));
            to = row.Email!; // the query matched on a non-null email
        }
        await SendAsync(OpsLog.Added, job.UserId, to, subject, body, cancellationToken);
    }

    // "Something is waiting for you". The rules are checked again now, and the email is claimed (NotifiedAt)
    // before it is sent, so a second job for the same waiting period, or a restart, finds nothing due. If
    // the send fails for a reason that may pass (a timeout, 429 or 5xx) the claim is given back, so the next pass
    // tries again. Any other failure keeps it: a timeout can come after Resend accepted the email, and a refused
    // one (a wrong key) would only fail again, so there is no retry until the person opens the project.
    private async Task HandleNotificationAsync(NotificationEmail job, CancellationToken cancellationToken)
    {
        string to, subject;
        EmailBody body;
        Guid memberId;
        DateTime? previous;
        DateTime claimedAt;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();
            var settings = scope.ServiceProvider.GetRequiredService<AuthSettings>();
            claimedAt = clock.GetUtcNow().UtcDateTime;

            var due = (await NotificationRules.DueAsync(db, claimedAt, job.UserId, job.ProjectId, cancellationToken)).SingleOrDefault();
            if (due is null) return;
            var project = await db.Projects.AsNoTracking()
                .SingleOrDefaultAsync(p => p.Id == job.ProjectId, cancellationToken);
            if (project is null) return;

            // Only one run can change NotifiedAt from the value it read.
            var previousValue = due.NotifiedAt;
            var claimed = await db.ProjectMembers
                .Where(m => m.Id == due.MemberId && m.NotifiedAt == previousValue)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.NotifiedAt, (DateTime?)claimedAt), cancellationToken);
            if (claimed == 0) return;

            // The project's address only: a person signs in the usual way.
            var link = settings.LinkBase + due.Destination;
            (subject, body) = templates.RenderNotification(
                due.Audience, due.Language, due.DisplayName, project.Title(due.Language), link);
            (to, memberId, previous) = (due.Email, due.MemberId, previousValue);
        }

        var outcome = await SendAsync(OpsLog.Notification, job.UserId, to, subject, body, cancellationToken);
        if (outcome is null || !Transient(outcome)) return;
        await using var undo = scopes.CreateAsyncScope();
        await undo.ServiceProvider.GetRequiredService<AppDbContext>().ProjectMembers
            .Where(m => m.Id == memberId && m.NotifiedAt == claimedAt)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.NotifiedAt, previous), CancellationToken.None);
    }

    // One line per email: the kind, the outcome and the person's id, never the address, subject, body or link.
    // Null when sent, otherwise why it failed.
    private async Task<Exception?> SendAsync(
        string kind, Guid? userId, string to, string subject, EmailBody body, CancellationToken cancellationToken)
    {
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            await sender.SendAsync(to, subject, body, cancellationToken);
            log.EmailSent(kind, OpsLog.Since(started), userId);
            return null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            // The type only: messages can hold the email body, and so the link.
            var delivery = ex as EmailDeliveryException;
            log.EmailFailed(kind, delivery?.Attempts ?? 1, OpsLog.Since(started), userId, ex.GetType().Name, delivery?.Status);
            return ex;
        }
    }

    // The failures worth another try: nothing was refused for good. Anything unknown is not retried.
    private static bool Transient(Exception ex) =>
        ex is EmailDeliveryException { Status: null or 429 or >= 500 };

    private async Task HandleAsync(SignInLinkRequest job, CancellationToken cancellationToken)
    {
        string to, language, link;
        string? code;
        Guid userId;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();
            var links = scope.ServiceProvider.GetRequiredService<SignInLinks>();

            // Check membership, rate limits and issue credentials together, so a
            // concurrent removal cannot leave a fresh code behind.
            await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
            var user = await db.Users.AsNoTracking()
                .Where(u => u.Email != null && u.Email == job.Email
                    && (u.IsConsultant || db.ProjectMembers.Any(m => m.UserId == u.Id)))
                .SingleOrDefaultAsync(cancellationToken);
            if (user is null) return;

            var now = clock.GetUtcNow().UtcDateTime;
            var since = now - TimeSpan.FromHours(1);
            var recent = await db.AuditEvents.CountAsync(a =>
                a.Action == "sign_in_link_requested" && a.ActorUserId == user.Id && a.CreatedAt > since, cancellationToken);
            if (recent >= MaxLinkRequestsPerEmailPerHour)
            {
                AuditLog.Add(db, clock, "sign_in_link_limited", user.Id, job.Ip);
                await db.SaveChangesAsync(cancellationToken);
                await tx.CommitAsync(cancellationToken);
                return;
            }

            // Only the newest emailed link works. Invitation links stay.
            await db.SignInTokens
                .Where(t => t.UserId == user.Id && t.Purpose == TokenPurpose.SignIn
                    && t.UsedAt == null && t.RevokedAt == null && t.ExpiresAt > now)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, (DateTime?)now), cancellationToken);
            (link, code) = await links.ForRequestAsync(user.Id);
            if (job.Destination is { } destination && await db.ProjectMembers.AnyAsync(
                    m => m.UserId == user.Id && m.ProjectId == destination.ProjectId, cancellationToken))
                link = WithDestination(link, destination.Path);
            AuditLog.Add(db, clock, "sign_in_link_requested", user.Id, job.Ip);
            await db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
            (to, language, userId) = (user.Email!, user.UiLanguage, user.Id); // the query above matched on a non-null email
        }

        var (subject, body) = templates.RenderSignIn(language, link, code);
        await SendAsync(OpsLog.SignIn, userId, to, subject, body, cancellationToken);
    }
}

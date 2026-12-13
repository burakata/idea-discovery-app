using IdeaDiscovery.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IdeaDiscovery.Api.Notifications;

public enum NotificationAudience { Consultant, OwnerDiscussion, OwnerSummary }

// One member who is due an email for one project. NotifiedAt is the value the claim compares against.
public sealed record DueNotification(
    Guid MemberId, Guid UserId, Guid ProjectId, NotificationAudience Audience,
    string Email, string DisplayName, string Language, DateTime? NotifiedAt)
{
    // Only ordinary room addresses. The recipient still needs their own session.
    public string Destination => Audience switch
    {
        NotificationAudience.OwnerDiscussion => $"/projects/{ProjectId}/discussion",
        NotificationAudience.OwnerSummary => $"/projects/{ProjectId}/summary",
        _ => $"/projects/{ProjectId}",
    };
}

// When a member is due a "something is waiting for you" email (R21). Everything is derived from
// the database, never from events, so a restart or a second run cannot lose or repeat one:
//  - A member is "armed" when no email has gone out for this waiting period: none ever, or the
//    last one was before the member last opened the project.
//  - Nobody is due while they are in the room: opened (or polling) within the last OpenedInterval.
//  - Burak is due when armed and something waits for him that started after he last opened it.
//  - An owner is due when armed, nothing went out in the last day, and since they last opened the
//    project Burak or the AI assistant wrote in the active conversation, or an early interpretation
//    was added or reworded that they have not reacted to on its current wording.
// People with no address, with the switch off, or who are not members are never due.
public static class NotificationRules
{
    public static readonly TimeSpan OwnerMinimumGap = TimeSpan.FromDays(1);
    // How long after the last recorded open a member still counts as being in the room.
    public static readonly TimeSpan OpenedInterval = TimeSpan.FromMinutes(5);
    // The write of "opened" is throttled to this. Well under OpenedInterval, so someone who keeps
    // polling never looks gone.
    public static readonly TimeSpan OpenedWriteInterval = TimeSpan.FromMinutes(1);

    // Everyone due now, or just one member's project when both ids are given.
    public static async Task<List<DueNotification>> DueAsync(
        AppDbContext db, DateTime now, Guid? userId, Guid? projectId, CancellationToken ct)
    {
        var members = from m in db.ProjectMembers
                      join u in db.Users on m.UserId equals u.Id
                      where u.Email != null && u.EmailNotifications
                      select new
                      {
                          m.Id, m.ProjectId, m.UserId, m.Role, m.JoinedAt, m.LastOpenedAt, m.NotifiedAt,
                          u.IsConsultant, u.Email, u.DisplayName, u.UiLanguage,
                      };
        if (userId is { } uid) members = members.Where(m => m.UserId == uid);
        if (projectId is { } pid) members = members.Where(m => m.ProjectId == pid);

        var due = new List<DueNotification>();
        foreach (var m in await members.AsNoTracking().ToListAsync(ct))
        {
            if (!Armed(m.NotifiedAt, m.LastOpenedAt)) continue;
            // Opened a moment ago (the room's polling counts): they are in the room and see it live.
            if (m.LastOpenedAt is { } opened && now - opened < OpenedInterval) continue;
            var since = m.LastOpenedAt ?? m.JoinedAt;
            NotificationAudience audience;
            if (m.IsConsultant)
            {
                audience = NotificationAudience.Consultant;
                if (!await WaitsForConsultantAsync(db, m.ProjectId, since, now, ct)) continue;
            }
            else if (m.Role == MemberRole.Owner)
            {
                if (m.NotifiedAt is { } last && now - last < OwnerMinimumGap) continue;
                var owner = await WaitingForOwnerAsync(db, m.ProjectId, m.UserId, since, ct);
                if (owner is null) continue;
                audience = owner.Value;
            }
            else continue;
            due.Add(new DueNotification(m.Id, m.UserId, m.ProjectId, audience, m.Email!, m.DisplayName, m.UiLanguage, m.NotifiedAt));
        }
        return due;
    }

    private static bool Armed(DateTime? notifiedAt, DateTime? openedAt) =>
        notifiedAt is null || (openedAt is { } opened && notifiedAt <= opened);

    private static Task<bool> WaitsForConsultantAsync(AppDbContext db, Guid projectId, DateTime since, DateTime now, CancellationToken ct) =>
        WaitingForConsultant.Items(db, now).AnyAsync(i => i.ProjectId == projectId && i.At > since, ct);

    private static async Task<NotificationAudience?> WaitingForOwnerAsync(
        AppDbContext db, Guid projectId, Guid userId, DateTime since, CancellationToken ct)
    {
        // Burak's or the AI assistant's message in the active conversation. Owners' messages never count.
        var message = await (from msg in db.Messages
                             join c in db.Conversations on msg.ConversationId equals c.Id
                             where c.ProjectId == projectId && c.State == ConversationState.Active && msg.CreatedAt > since
                                 && (msg.AuthorKind == MessageAuthorKind.Assistant
                                     || db.Users.Any(u => u.Id == msg.AuthorId && u.IsConsultant))
                             select msg.Id).AnyAsync(ct);
        if (message) return NotificationAudience.OwnerDiscussion;

        var summary = await db.SummaryStatements.AnyAsync(s =>
            s.ProjectId == projectId && s.Group == SummaryGroup.Early && s.RemovedAt == null && s.UpdatedAt > since
            && !db.SummaryReactions.Any(r => r.StatementId == s.Id && r.UserId == userId && r.StatementVersion == s.Version), ct);
        return summary ? NotificationAudience.OwnerSummary : null;
    }

    // Called when a member reads the project's room. Throttled, except when an email has gone out
    // since the last recorded open: that one is written at once, so it re-arms the member.
    public static Task RecordOpenAsync(AppDbContext db, Guid userId, Guid projectId, DateTime now)
    {
        var stale = now - OpenedWriteInterval;
        return db.ProjectMembers
            .Where(m => m.ProjectId == projectId && m.UserId == userId
                && (m.LastOpenedAt == null || m.LastOpenedAt < stale
                    || (m.NotifiedAt != null && m.NotifiedAt > m.LastOpenedAt)))
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.LastOpenedAt, (DateTime?)now));
    }
}

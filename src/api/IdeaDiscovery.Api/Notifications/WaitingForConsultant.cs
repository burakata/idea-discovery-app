using IdeaDiscovery.Api.Data;

namespace IdeaDiscovery.Api.Notifications;

// What waits for Burak, in one place (R21): the items that make "something is waiting for you" true
// for a project. Each kind of item that needs his action is one more line in Items; the notification
// emails and nothing else read it, so a new kind (a specialist's result, a sketch) only has to be added here.
public static class WaitingForConsultant
{
    public sealed class Item
    {
        public Guid ProjectId { get; set; }
        // When it started waiting.
        public DateTime At { get; set; }
    }

    public static IQueryable<Item> Items(AppDbContext db, DateTime now) =>
        // A Lead draft Ready for his review.
        db.LeadDrafts.Where(d => d.State == LeadDraftState.Ready)
            .Select(d => new Item { ProjectId = d.ProjectId, At = d.UpdatedAt })
        // A summary suggestion Ready.
        .Concat(db.SummaryProposals.Where(p => p.State == SummaryProposalState.Ready)
            .Select(p => new Item { ProjectId = p.ProjectId, At = p.CreatedAt }))
        // A join request still open.
        .Concat(db.JoinRequests.Where(r => r.State == JoinRequestState.Pending && r.ExpiresAt > now)
            .Select(r => new Item { ProjectId = r.ProjectId, At = r.CreatedAt }));
}

using System.Net;
using IdeaDiscovery.Api.Data;
using Microsoft.EntityFrameworkCore;
using static IdeaDiscovery.Api.Tests.DeletionTestSupport;

namespace IdeaDiscovery.Api.Tests;

// Burak deletes a person or a project inside the app (PRD M4).
public sealed class DeletionTests
{
    private static string PersonUrl(Guid id) => $"/consultant/people/{id}/delete";

    private static string ProjectUrl(Guid id) => $"/consultant/projects/{id}/delete";

    private static long BrokenReferences(RoomsFactory f) => f.WithDb(db =>
        db.Database.SqlQueryRaw<long>("SELECT COUNT(*) AS Value FROM pragma_foreign_key_check").AsEnumerable().Single());

    [Fact]
    public async Task Only_the_consultant_may_delete_and_a_refusal_changes_nothing()
    {
        using var f = new RoomsFactory();
        var a = f.SeedEverything("a");
        var owner = await f.SignedIn(a.Owner);
        var anonymous = f.NewPerson();
        var burak = await f.ConsultantSignedIn();
        var before = f.Rows();

        foreach (var (url, body) in new (string, object)[]
        {
            (PersonUrl(a.Owner), new { confirmName = "Owner a", withMessages = true }),
            (ProjectUrl(a.Project), new { confirmName = a.Title }),
        })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.Post(url, body)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await owner.Post(url, body)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await burak.Post(url, body, csrf: false)).StatusCode);
        }

        foreach (var wrong in new[] { null, "", "   ", "owner a", "Owner" })
        {
            var response = await burak.Post(PersonUrl(a.Owner), new { confirmName = wrong, withMessages = false });
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await burak.Post(ProjectUrl(a.Project), new { confirmName = "another" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await burak.Post(PersonUrl(Guid.NewGuid()), new { confirmName = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await burak.Post(ProjectUrl(Guid.NewGuid()), new { confirmName = "x" })).StatusCode);
        var self = f.WithDb(db => db.Users.Single(u => u.IsConsultant).DisplayName);
        Assert.Equal(HttpStatusCode.Conflict, (await burak.Post(PersonUrl(f.ConsultantId()), new { confirmName = self })).StatusCode);

        var after = f.Rows();
        // Signing in and out of the checks writes nothing to these.
        foreach (var table in before.Keys) Assert.Equal(before[table], after[table]);
    }

    [Fact]
    public async Task Deleting_a_person_keeps_their_messages_as_a_former_participant()
    {
        using var f = new RoomsFactory();
        var a = f.SeedEverything("a");
        var owner = await f.SignedIn(a.Owner);
        var burak = await f.ConsultantSignedIn();

        var response = await burak.Post(PersonUrl(a.Owner), new { confirmName = " Owner a ", withMessages = false });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        f.WithDb(db =>
        {
            var user = db.Users.Single(u => u.Id == a.Owner);
            Assert.Null(user.Email);
            Assert.Equal("", user.DisplayName);
            Assert.True(db.Messages.Any(m => m.Id == a.OwnerMessage));
            Assert.False(db.ProjectMembers.Any(m => m.UserId == a.Owner));
            Assert.False(db.UserSessions.Any(s => s.UserId == a.Owner));
            Assert.False(db.SummaryReactions.Any(r => r.UserId == a.Owner));
            // The summary run in flight may have read what was deleted: its answer will be thrown away.
            Assert.Equal(SummaryProposalRunState.Closed, db.SummaryProposalRuns.Single(r => r.Id == a.SummaryRun).State);
            var entry = db.AuditEvents.Single(e => e.Action == "person_deleted_by_hand");
            Assert.Equal($"user:{a.Owner} messages:kept", entry.Details);
            Assert.Equal(f.ConsultantId(), entry.ActorUserId);
            return 0;
        });
        Assert.Equal(0, BrokenReferences(f));
        Assert.Equal(HttpStatusCode.Unauthorized, (await owner.Me()).StatusCode);
        var messages = await burak.Http.GetAsync($"/projects/{a.Project}/conversations/1/messages");
        Assert.Contains("words of a", await messages.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Deleting_a_former_member_without_reactions_clears_private_notes_even_when_messages_stay()
    {
        using var f = new RoomsFactory();
        var spoke = f.SeedEverything("spoke");
        var left = f.SeedEverything("left");
        var other = f.SeedEverything("other");
        var former = f.SeedOwner("former@example.test", "Former owner");
        var burak = await f.ConsultantSignedIn();
        // Two independent traces: only a message in one project, only a removal in the other.
        f.WithDb(db =>
        {
            db.Messages.Single(m => m.Id == spoke.OwnerMessage).AuthorId = former;
            db.AuditEvents.Add(new AuditEvent
            {
                Id = Guid.NewGuid(), Action = "member_removed", ProjectId = left.Project,
                ActorUserId = f.ConsultantId(), Details = $"user:{former}", CreatedAt = f.Now,
            });
            return db.SaveChanges();
        });

        var response = await burak.Post(PersonUrl(former), new { confirmName = "Former owner", withMessages = false });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        f.WithDb(db =>
        {
            Assert.True(db.Messages.Any(m => m.Id == spoke.OwnerMessage && m.AuthorId == former));
            Assert.Equal(other.Project, db.AgentRuns.Single().ProjectId);
            Assert.Equal(other.OwnerMessage, db.AgentRunSources.Single().MessageId);
            Assert.Equal(other.Project, db.LeadDrafts.Single().ProjectId);
            Assert.Equal(other.Project, db.SummaryProposals.Single().ProjectId);
            Assert.Equal(SummaryProposalRunState.Closed, db.SummaryProposalRuns.Single(r => r.Id == left.SummaryRun).State);
            return 0;
        });
        Assert.Equal(0, BrokenReferences(f));
    }

    [Fact]
    public async Task Deleting_a_person_with_their_messages_removes_them_and_nobody_elses()
    {
        using var f = new RoomsFactory();
        var a = f.SeedEverything("a");
        var b = f.SeedEverything("b");
        var burak = await f.ConsultantSignedIn();

        var response = await burak.Post(PersonUrl(a.Owner), new { confirmName = "Owner a", withMessages = true });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        f.WithDb(db =>
        {
            Assert.False(db.Users.Any(u => u.Id == a.Owner));
            Assert.False(db.Messages.Any(m => m.Id == a.OwnerMessage));
            Assert.False(db.MessageTranslations.Any(t => t.MessageId == a.OwnerMessage));
            Assert.True(db.Users.Any(u => u.Id == b.Owner && u.DisplayName == "Owner b"));
            Assert.True(db.Messages.Any(m => m.Id == b.OwnerMessage));
            Assert.Equal(SummaryProposalRunState.Drafting, db.SummaryProposalRuns.Single(r => r.Id == b.SummaryRun).State);
            Assert.Equal($"user:{a.Owner} messages:deleted", db.AuditEvents.Single(e => e.Action == "person_deleted_by_hand").Details);
            return 0;
        });
        Assert.Equal(0, BrokenReferences(f));
    }

    [Fact]
    public async Task Deleting_a_project_leaves_no_row_of_it_and_touches_no_other_project()
    {
        using var f = new RoomsFactory();
        var burak = await f.ConsultantSignedIn();
        var empty = f.Rows();
        var other = f.SeedEverything("b");
        var onlyOther = f.Rows();
        var a = f.SeedEverything("a");
        var all = f.Rows();
        // A table this test does not fill would not be checked: a new one must be seeded here.
        foreach (var table in all.Keys)
            Assert.True(onlyOther[table].Count > empty[table].Count, $"{table} is not seeded");

        // The title in the other language counts too.
        var response = await burak.Post(ProjectUrl(a.Project), new { confirmName = "a fikir" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var after = f.Rows();
        // The people keep their accounts and sign-ins; the spent translation calls are only counts.
        var kept = new[] { "Users", "UserSessions", "TranslationSpends" };
        foreach (var table in all.Keys)
        {
            if (kept.Contains(table)) Assert.Equal(all[table], after[table]);
            else if (table != "AuditEvents") Assert.Equal(onlyOther[table], after[table]);
        }
        // The log: the project's entries are gone, one entry says it was deleted.
        f.WithDb(db =>
        {
            Assert.False(db.AuditEvents.Any(e => e.ProjectId == a.Project));
            Assert.Equal(2, db.AuditEvents.Count(e => e.ProjectId == other.Project));
            var entry = db.AuditEvents.Single(e => e.Action == "project_deleted");
            Assert.Equal($"project:{a.Project}", entry.Details);
            Assert.Null(entry.ProjectId);
            return 0;
        });
        Assert.DoesNotContain(after.Where(t => t.Key != "AuditEvents").SelectMany(t => t.Value),
            row => row.Contains(a.Project.ToString(), StringComparison.OrdinalIgnoreCase)
                || row.Contains(a.Conversation.ToString(), StringComparison.OrdinalIgnoreCase));
        Assert.Equal(0, BrokenReferences(f));
        Assert.Equal(HttpStatusCode.NotFound, (await burak.Post(ProjectUrl(a.Project), new { confirmName = a.Title })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await burak.Http.GetAsync($"/projects/{a.Project}")).StatusCode);
    }
}

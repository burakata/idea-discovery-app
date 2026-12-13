using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using IdeaDiscovery.Api.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace IdeaDiscovery.Api.Tests;

// Runs the real deploy/cleanup.sh with bash and the sqlite3 command-line tool against
// database files built by the app's own migrations and filled through its entities, so
// the tests follow schema changes. The script is the one used on the server for
// "Delete one person's account" and after a rollback (docs/deployment.md).
//
// Skipped where bash or sqlite3 is not installed, unless CLEANUP_SCRIPT_TESTS_REQUIRED=1
// (set in CI), when a missing tool makes the tests fail instead.
public sealed class CleanupScriptTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);

    // ---- delete-person ----

    [CleanupFact]
    public void Deleting_a_person_keeps_their_messages_and_removes_what_identifies_them()
    {
        using var f = new Databases();
        var w = f.Seeded("db");
        var drafts = Count(w.Path, "SELECT COUNT(*) FROM LeadDrafts");

        var run = Cleanup.Run("delete-person", w.Path, w.A.ToString());

        Assert.True(run.Exit == 0, run.Text);
        var a = w.A;
        var b = w.B;
        Assert.Equal(0, Count(w.Path, $"SELECT COUNT(*) FROM UserSessions WHERE UserId = '{a}' COLLATE NOCASE"));
        Assert.Equal(1, Count(w.Path, $"SELECT COUNT(*) FROM UserSessions WHERE UserId = '{b}' COLLATE NOCASE"));
        Assert.Equal(0, Count(w.Path, $"SELECT COUNT(*) FROM SignInTokens WHERE UserId = '{a}' COLLATE NOCASE OR lower(InvitationId) IN ('{w.InvitationAccepted}', '{w.InvitationByEmail}')"));
        Assert.Equal(2, Count(w.Path, $"SELECT COUNT(*) FROM SignInTokens WHERE UserId = '{b}' COLLATE NOCASE OR lower(InvitationId) = '{w.InvitationB}'"));
        Assert.Equal(0, Count(w.Path, $"SELECT COUNT(*) FROM Invitations WHERE lower(Id) IN ('{w.InvitationAccepted}', '{w.InvitationByEmail}')"));
        Assert.Equal(1, Count(w.Path, $"SELECT COUNT(*) FROM Invitations WHERE Id = '{w.InvitationB}' COLLATE NOCASE"));
        Assert.Equal(0, Count(w.Path, $"SELECT COUNT(*) FROM JoinRequests WHERE UserId = '{a}' COLLATE NOCASE"));
        Assert.Equal(1, Count(w.Path, $"SELECT COUNT(*) FROM JoinRequests WHERE UserId = '{b}' COLLATE NOCASE"));
        Assert.Equal(0, Count(w.Path, $"SELECT COUNT(*) FROM AuditEvents WHERE Details LIKE 'request:{w.JoinRequestA}%'"));
        Assert.Equal(2, Count(w.Path, $"SELECT COUNT(*) FROM AuditEvents WHERE Details LIKE 'request:{w.JoinRequestB}%'"));
        Assert.Equal(0, Count(w.Path, $"SELECT COUNT(*) FROM ProjectMembers WHERE UserId = '{a}' COLLATE NOCASE"));
        Assert.Equal(1, Count(w.Path, $"SELECT COUNT(*) FROM ProjectMembers WHERE UserId = '{b}' COLLATE NOCASE"));
        Assert.Equal(0, Count(w.Path, $"SELECT COUNT(*) FROM SummaryReactions WHERE UserId = '{a}' COLLATE NOCASE"));
        Assert.Equal(1, Count(w.Path, $"SELECT COUNT(*) FROM SummaryReactions WHERE UserId = '{b}' COLLATE NOCASE"));
        Assert.Equal(0, Count(w.Path, $"SELECT COUNT(*) FROM SummaryStatementSpeakers WHERE UserId = '{a}' COLLATE NOCASE"));
        Assert.Equal(1, Count(w.Path, $"SELECT COUNT(*) FROM SummaryStatementSpeakers WHERE UserId = '{b}' COLLATE NOCASE"));
        // The translations of A's corrections go with them; B's stay.
        Assert.Equal(0, Count(w.Path, $"SELECT COUNT(*) FROM SummaryCorrectionTranslations WHERE Text = 'translation-of-a'"));
        Assert.Equal(1, Count(w.Path, $"SELECT COUNT(*) FROM SummaryCorrectionTranslations WHERE Text = 'translation-of-b'"));
        Assert.Equal(0, Count(w.Path, $"SELECT COUNT(*) FROM AuditEvents WHERE ActorUserId = '{a}' COLLATE NOCASE"));
        Assert.Equal(1, Count(w.Path, $"SELECT COUNT(*) FROM AuditEvents WHERE ActorUserId = '{b}' COLLATE NOCASE"));

        // The drafts stay, but no longer point at the person.
        Assert.Equal(drafts, Count(w.Path, "SELECT COUNT(*) FROM LeadDrafts"));
        Assert.Equal(0, Count(w.Path, $"SELECT COUNT(*) FROM LeadDrafts WHERE RequestedById = '{a}' COLLATE NOCASE OR DecidedById = '{a}' COLLATE NOCASE"));
        Assert.Equal(1, Count(w.Path, $"SELECT COUNT(*) FROM LeadDrafts WHERE Id = '{w.DraftApproved}' COLLATE NOCASE AND RequestedById IS NULL AND DecidedById IS NULL"));

        // Burak's own entries about the person stay, without the hash of the address.
        Assert.Equal($"user:{a}", Text(w.Path, $"SELECT Details FROM AuditEvents WHERE Action = 'member_added' AND Details LIKE 'user:{a}%'"));
        Assert.Equal($"invitation:{w.InvitationByEmail}", Text(w.Path, $"SELECT Details FROM AuditEvents WHERE Action = 'invitation_created' AND Details LIKE 'invitation:{w.InvitationByEmail}%'"));
        Assert.Equal($"user:{b} to:hashB", Text(w.Path, $"SELECT Details FROM AuditEvents WHERE Action = 'member_added' AND Details LIKE 'user:{b}%'"));

        // The account row is blanked, not removed, and the messages stay.
        Assert.Equal("1||en", Text(w.Path, $"SELECT (Email IS NULL) || '|' || DisplayName || '|' || UiLanguage FROM Users WHERE Id = '{a}' COLLATE NOCASE"));
        Assert.Equal(1, Count(w.Path, $"SELECT COUNT(*) FROM Messages WHERE AuthorId = '{a}' COLLATE NOCASE"));
        Assert.Equal(2, Count(w.Path, "SELECT COUNT(*) FROM MessageTranslations"));
        Assert.Equal($"user:{a} messages:kept", Text(w.Path, "SELECT Details FROM AuditEvents WHERE Action = 'person_deleted_by_hand'"));
        Assert.Equal(1, Count(w.Path, "SELECT COUNT(*) FROM AuditEvents WHERE Action = 'person_deleted_by_hand'"));

        // The other person in the same project is untouched.
        Assert.Equal("b@example.test|B|tr", Text(w.Path, $"SELECT Email || '|' || DisplayName || '|' || UiLanguage FROM Users WHERE Id = '{b}' COLLATE NOCASE"));
        Assert.Equal(2, Count(w.Path, $"SELECT COUNT(*) FROM Messages WHERE AuthorId = '{b}' COLLATE NOCASE"));
        Assert.Equal("ok", Text(w.Path, "PRAGMA integrity_check"));
    }

    [CleanupFact]
    public void Deleting_a_person_with_their_messages_removes_the_messages_and_what_quotes_them()
    {
        using var f = new Databases();
        var w = f.Seeded("db");

        var run = Cleanup.Run("delete-person", w.Path, w.A.ToString().ToUpperInvariant(), "--with-messages");

        Assert.True(run.Exit == 0, run.Text);
        Assert.Equal(0, Count(w.Path, $"SELECT COUNT(*) FROM Messages WHERE AuthorId = '{w.A}' COLLATE NOCASE"));
        Assert.Equal(0, Count(w.Path, $"SELECT COUNT(*) FROM MessageTranslations WHERE MessageId = '{w.MessageA}' COLLATE NOCASE"));
        // The other messages, and their translations, stay.
        Assert.Equal(1, Count(w.Path, $"SELECT COUNT(*) FROM MessageTranslations WHERE MessageId = '{w.MessageB}' COLLATE NOCASE"));
        Assert.Equal(3, Count(w.Path, "SELECT COUNT(*) FROM Messages"));
        // The draft that answered the person's message, and the unapproved draft of the
        // conversation they wrote in, are gone.
        Assert.Equal(0, Count(w.Path, $"SELECT COUNT(*) FROM LeadDrafts WHERE lower(Id) IN ('{w.DraftAnswering}', '{w.DraftReady}')"));
        // An approved draft there loses the model's own text.
        Assert.Equal("published", Text(w.Path, $"SELECT OriginalText FROM LeadDrafts WHERE Id = '{w.DraftApproved}' COLLATE NOCASE"));
        // A conversation the person did not write in is not touched.
        Assert.Equal("model text", Text(w.Path, $"SELECT OriginalText FROM LeadDrafts WHERE Id = '{w.DraftOtherConversation}' COLLATE NOCASE"));
        Assert.Equal(0, Count(w.Path, $"SELECT COUNT(*) FROM Users WHERE Id = '{w.A}' COLLATE NOCASE"));
        Assert.Equal($"user:{w.A} messages:deleted", Text(w.Path, "SELECT Details FROM AuditEvents WHERE Action = 'person_deleted_by_hand'"));
        Assert.Equal(1, Count(w.Path, $"SELECT COUNT(*) FROM Users WHERE Id = '{w.B}' COLLATE NOCASE"));
        Assert.Equal(0, Count(w.Path, $"SELECT COUNT(*) FROM UserSessions WHERE UserId = '{w.A}' COLLATE NOCASE"));
    }

    [CleanupFact]
    public void A_wrong_call_changes_nothing_and_fails()
    {
        using var f = new Databases();
        var w = f.Seeded("db");
        var before = FileHash(w.Path);
        var snapshot = Snapshot(w.Path);

        var refused = new (string Why, string[] Args)[]
        {
            ("the consultant", ["delete-person", w.Path, w.Consultant.ToString()]),
            ("an unknown person", ["delete-person", w.Path, Guid.NewGuid().ToString()]),
            ("a malformed id", ["delete-person", w.Path, "not-an-id"]),
            ("an id with SQL in it", ["delete-person", w.Path, "' OR 1=1 --"]),
            ("an unknown flag", ["delete-person", w.Path, w.A.ToString(), "--everything"]),
            ("no database file", ["delete-person", w.Path + ".missing", w.A.ToString()]),
            ("a quote in the path", ["delete-person", w.Path + "'", w.A.ToString()]),
            ("an unknown command", ["wipe", w.Path]),
        };
        foreach (var (why, args) in refused)
        {
            var run = Cleanup.Run(args);

            Assert.True(run.Exit != 0, why + ": " + run.Text);
            Assert.Equal(before, FileHash(w.Path));
            Assert.Equal(snapshot, Snapshot(w.Path));
        }
    }

    // ---- replay ----

    [CleanupFact]
    public void Replaying_repeats_what_was_done_after_the_copy_and_a_second_run_changes_nothing()
    {
        using var f = new Databases();
        var restored = f.Seeded("restored");
        var older = f.CopyOf(restored, "older");
        var replaced = f.CopyOf(restored, "replaced");
        var later = Now.AddDays(1);

        // What Burak did on the live database after the copy was taken.
        f.WithDb(replaced.Path, db =>
        {
            // A member removed.
            db.ProjectMembers.RemoveRange(db.ProjectMembers.Where(m => m.UserId == restored.RemovedOwner));
            db.AuditEvents.Add(Audit("member_removed", restored.Consultant, restored.Project, $"user:{restored.RemovedOwner}", later));
            // A member removed and added again afterwards: must stay a member.
            db.ProjectMembers.RemoveRange(db.ProjectMembers.Where(m => m.UserId == restored.ReAddedOwner));
            db.AuditEvents.Add(Audit("member_removed", restored.Consultant, restored.Project, $"user:{restored.ReAddedOwner}", later));
            db.ProjectMembers.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = restored.Project, UserId = restored.ReAddedOwner, Role = MemberRole.Owner, JoinedAt = later.AddDays(1) });
            // An invitation revoked, a join request rejected.
            db.Invitations.Single(i => i.Id == restored.InvitationToRevoke).RevokedAt = later;
            var rejected = db.JoinRequests.Single(r => r.Id == restored.JoinRequestToReject);
            rejected.State = JoinRequestState.Rejected;
            rejected.DecidedAt = later;
            rejected.DecidedById = restored.Consultant;
            // A join request linked to no account, deleted by hand as the docs' delete_requests does.
            db.AuditEvents.RemoveRange(db.AuditEvents.Where(e => e.Details!.StartsWith($"request:{restored.JoinRequestToDelete}")));
            db.JoinRequests.Remove(db.JoinRequests.Single(r => r.Id == restored.JoinRequestToDelete));
            db.AuditEvents.Add(Audit("join_request_deleted_by_hand", null, null, $"request:{restored.JoinRequestToDelete}", later));
            return 0;
        });
        // A person deleted by hand, with the script itself.
        var deleted = Cleanup.Run("delete-person", replaced.Path, restored.A.ToString());
        Assert.True(deleted.Exit == 0, deleted.Text);

        var first = Cleanup.Run("replay", restored.Path, replaced.Path);

        Assert.True(first.Exit == 0, first.Text);
        Assert.Equal(0, Count(restored.Path, $"SELECT COUNT(*) FROM ProjectMembers WHERE UserId = '{restored.RemovedOwner}' COLLATE NOCASE"));
        Assert.Equal(1, Count(restored.Path, $"SELECT COUNT(*) FROM ProjectMembers WHERE UserId = '{restored.ReAddedOwner}' COLLATE NOCASE"));
        Assert.Equal(1, Count(restored.Path, $"SELECT COUNT(*) FROM ProjectMembers WHERE UserId = '{restored.B}' COLLATE NOCASE"));
        Assert.Equal(1, Count(restored.Path, $"SELECT COUNT(*) FROM Invitations WHERE Id = '{restored.InvitationToRevoke}' COLLATE NOCASE AND RevokedAt IS NOT NULL"));
        Assert.Equal(1, Count(restored.Path, $"SELECT COUNT(*) FROM Invitations WHERE Id = '{restored.InvitationB}' COLLATE NOCASE AND RevokedAt IS NULL"));
        Assert.Equal("Rejected", Text(restored.Path, $"SELECT State FROM JoinRequests WHERE Id = '{restored.JoinRequestToReject}' COLLATE NOCASE"));
        Assert.Equal(1, Count(restored.Path, $"SELECT COUNT(*) FROM JoinRequests WHERE Id = '{restored.JoinRequestToReject}' COLLATE NOCASE AND DecidedById = '{restored.Consultant}' COLLATE NOCASE"));
        Assert.Equal(0, Count(restored.Path, $"SELECT COUNT(*) FROM JoinRequests WHERE Id = '{restored.JoinRequestToDelete}' COLLATE NOCASE"));
        Assert.Equal(0, Count(restored.Path, $"SELECT COUNT(*) FROM AuditEvents WHERE Action = 'join_requested' AND Details LIKE 'request:{restored.JoinRequestToDelete}%'"));
        Assert.Equal(1, Count(restored.Path, "SELECT COUNT(*) FROM AuditEvents WHERE Action = 'join_request_deleted_by_hand'"));
        Assert.Equal("Pending", Text(restored.Path, $"SELECT State FROM JoinRequests WHERE Id = '{restored.JoinRequestToKeep}' COLLATE NOCASE"));
        // The person deleted by hand is gone from the restored database too.
        Assert.Equal("1||en", Text(restored.Path, $"SELECT (Email IS NULL) || '|' || DisplayName || '|' || UiLanguage FROM Users WHERE Id = '{restored.A}' COLLATE NOCASE"));
        Assert.Equal(0, Count(restored.Path, $"SELECT COUNT(*) FROM UserSessions WHERE UserId = '{restored.A}' COLLATE NOCASE"));
        Assert.Equal(0, Count(restored.Path, $"SELECT COUNT(*) FROM ProjectMembers WHERE UserId = '{restored.A}' COLLATE NOCASE"));
        Assert.Equal($"user:{restored.A} messages:kept", Text(restored.Path, "SELECT Details FROM AuditEvents WHERE Action = 'person_deleted_by_hand'"));
        Assert.Equal(1, Count(restored.Path, $"SELECT COUNT(*) FROM Messages WHERE AuthorId = '{restored.A}' COLLATE NOCASE"));
        Assert.Equal(1, Count(restored.Path, $"SELECT COUNT(*) FROM UserSessions WHERE UserId = '{restored.B}' COLLATE NOCASE"));

        var afterFirst = Snapshot(restored.Path);
        var second = Cleanup.Run("replay", restored.Path, replaced.Path);

        Assert.True(second.Exit == 0, second.Text);
        Assert.Equal(afterFirst, Snapshot(restored.Path));
        Assert.Equal("ok", Text(restored.Path, "PRAGMA integrity_check"));

        // A later restore knows only the last restored database, not the original live one.
        var nextRestore = Cleanup.Run("replay", older.Path, restored.Path);
        Assert.True(nextRestore.Exit == 0, nextRestore.Text);
        Assert.Equal(0, Count(older.Path, $"SELECT COUNT(*) FROM ProjectMembers WHERE UserId = '{restored.RemovedOwner}' COLLATE NOCASE"));
        Assert.Equal(1, Count(older.Path, $"SELECT COUNT(*) FROM ProjectMembers WHERE UserId = '{restored.ReAddedOwner}' COLLATE NOCASE"));
        Assert.Equal(1, Count(older.Path, $"SELECT COUNT(*) FROM AuditEvents WHERE Action = 'member_removed' AND Details = 'user:{restored.RemovedOwner}'"));
        Assert.Equal(0, Count(older.Path, "SELECT COUNT(*) FROM pragma_foreign_key_check"));
    }

    [CleanupFact]
    public void Removal_survives_a_restore_to_a_copy_without_the_account()
    {
        using var f = new Databases();
        var original = f.Seeded("original");
        var live = f.CopyOf(original, "live");
        var withoutAccount = f.CopyOf(original, "without-account");
        f.WithDb(live.Path, db =>
        {
            db.ProjectMembers.RemoveRange(db.ProjectMembers.Where(m => m.UserId == original.RemovedOwner));
            db.AuditEvents.Add(Audit("member_removed", original.Consultant, original.Project, $"user:{original.RemovedOwner}", Now.AddDays(1)));
            return 0;
        });
        f.WithDb(withoutAccount.Path, db =>
        {
            db.ProjectMembers.RemoveRange(db.ProjectMembers.Where(m => m.UserId == original.RemovedOwner));
            db.Users.Remove(db.Users.Single(u => u.Id == original.RemovedOwner));
            return 0;
        });

        var first = Cleanup.Run("replay", withoutAccount.Path, live.Path);
        Assert.True(first.Exit == 0, first.Text);
        var second = Cleanup.Run("replay", original.Path, withoutAccount.Path);
        Assert.True(second.Exit == 0, second.Text);
        Assert.Equal(0, Count(original.Path, $"SELECT COUNT(*) FROM ProjectMembers WHERE UserId = '{original.RemovedOwner}' COLLATE NOCASE"));
    }

    [CleanupFact]
    public void Removal_survives_a_restore_to_a_copy_from_before_the_project_existed()
    {
        using var f = new Databases();
        var before = f.Seeded("before");
        var original = f.CopyOf(before, "original");
        var project = Guid.NewGuid();
        f.WithDb(original.Path, db =>
        {
            db.Projects.Add(new Project
            {
                Id = project, TitleEn = "New", TitleTr = "Yeni", IntroEn = "i", IntroTr = "i",
                Status = "Active", CreatedAt = Now, CreatedById = original.Consultant,
            });
            db.ProjectMembers.Add(new ProjectMember
            {
                Id = Guid.NewGuid(), ProjectId = project, UserId = original.RemovedOwner, Role = MemberRole.Owner, JoinedAt = Now,
            });
            return 0;
        });
        var live = f.CopyOf(original, "live");
        f.WithDb(live.Path, db =>
        {
            db.ProjectMembers.Remove(db.ProjectMembers.Single(m => m.ProjectId == project));
            db.AuditEvents.Add(Audit("member_removed", original.Consultant, project, $"user:{original.RemovedOwner}", Now.AddDays(1)));
            return 0;
        });
        Exec(live.Path, "UPDATE AuditEvents SET ProjectId = lower(ProjectId) WHERE Action = 'member_removed'");

        var first = Cleanup.Run("replay", before.Path, live.Path);
        Assert.True(first.Exit == 0, first.Text);
        Assert.Equal(0, Count(before.Path, $"SELECT COUNT(*) FROM Projects WHERE Id = '{project}' COLLATE NOCASE"));
        var second = Cleanup.Run("replay", original.Path, before.Path);
        Assert.True(second.Exit == 0, second.Text);
        Assert.Equal(0, Count(original.Path, $"SELECT COUNT(*) FROM ProjectMembers WHERE ProjectId = '{project}' COLLATE NOCASE"));
        Assert.Equal(1, Count(original.Path, $"SELECT COUNT(*) FROM ProjectMembers WHERE UserId = '{original.RemovedOwner}' COLLATE NOCASE"));
    }

    [CleanupFact]
    public void Replaying_replays_a_person_deleted_with_their_messages()
    {
        using var f = new Databases();
        var restored = f.Seeded("restored");
        var replaced = f.CopyOf(restored, "replaced");
        Assert.True(Cleanup.Run("delete-person", replaced.Path, restored.A.ToString(), "--with-messages").Exit == 0);

        var run = Cleanup.Run("replay", restored.Path, replaced.Path);

        Assert.True(run.Exit == 0, run.Text);
        Assert.Equal(0, Count(restored.Path, $"SELECT COUNT(*) FROM Users WHERE Id = '{restored.A}' COLLATE NOCASE"));
        Assert.Equal(0, Count(restored.Path, $"SELECT COUNT(*) FROM Messages WHERE AuthorId = '{restored.A}' COLLATE NOCASE"));
        Assert.Equal(0, Count(restored.Path, $"SELECT COUNT(*) FROM LeadDrafts WHERE lower(Id) IN ('{restored.DraftAnswering}', '{restored.DraftReady}')"));
        Assert.Equal("published", Text(restored.Path, $"SELECT OriginalText FROM LeadDrafts WHERE Id = '{restored.DraftApproved}' COLLATE NOCASE"));
        Assert.Equal($"user:{restored.A} messages:deleted", Text(restored.Path, "SELECT Details FROM AuditEvents WHERE Action = 'person_deleted_by_hand'"));
        Assert.Equal(1, Count(restored.Path, $"SELECT COUNT(*) FROM Users WHERE Id = '{restored.B}' COLLATE NOCASE"));
    }

    [CleanupFact]
    public void Replaying_removes_what_only_a_deletion_by_hand_can_have_taken_from_the_replaced_database()
    {
        using var f = new Databases();
        var restored = f.Seeded("restored");
        var lateInvitation = Guid.NewGuid();
        var lateRequest = Guid.NewGuid();
        var memberInvitation = Guid.NewGuid();
        var acceptedInvitation = Guid.NewGuid();
        var acceptedUser = Guid.NewGuid();
        var memberUser = Guid.NewGuid();
        f.WithDb(restored.Path, db =>
        {
            Invitation Pending(Guid id, string email) => new()
            {
                Id = id, ProjectId = restored.Project, Email = email, DisplayName = "Name of " + email, CreatedById = restored.Consultant,
                CreatedAt = Now.AddDays(-1), ExpiresAt = Now.AddDays(6),
            };
            db.Invitations.AddRange(Pending(lateInvitation, "late@example.test"), Pending(memberInvitation, "member@example.test"), Pending(acceptedInvitation, "accepted@example.test"));
            db.SignInTokens.Add(new SignInToken
            {
                Id = Guid.NewGuid(), TokenHash = "tok-late", Purpose = TokenPurpose.Invitation, InvitationId = lateInvitation,
                CreatedAt = Now.AddDays(-1), ExpiresAt = Now.AddDays(1),
            });
            db.AuditEvents.Add(Audit("invitation_created", restored.Consultant, restored.Project, $"invitation:{lateInvitation} to:hashLate", Now.AddDays(-1)));
            db.JoinRequests.Add(new JoinRequest
            {
                Id = lateRequest, ProjectId = restored.Project, Name = "Late Name", SecretHash = "s", Device = "d", IpAddress = "203.0.113.50",
                CreatedAt = Now.AddDays(-1), ExpiresAt = Now.AddDays(6), State = JoinRequestState.Pending,
            });
            db.AuditEvents.Add(Audit("join_requested", null, restored.Project, $"request:{lateRequest}", Now.AddDays(-1)));
            return 0;
        });
        var replaced = f.CopyOf(restored, "replaced");
        f.WithDb(replaced.Path, db =>
        {
            // Accepted after the copy, then deleted by hand: the rows are gone from the replaced database.
            db.SignInTokens.RemoveRange(db.SignInTokens.Where(t => t.InvitationId == lateInvitation));
            db.Invitations.Remove(db.Invitations.Single(i => i.Id == lateInvitation));
            db.AuditEvents.RemoveRange(db.AuditEvents.Where(e => e.Details!.StartsWith($"request:{lateRequest}")));
            db.JoinRequests.Remove(db.JoinRequests.Single(r => r.Id == lateRequest));
            // Accepted after the copy by someone who is no longer a member; and by someone who still is.
            db.Users.Add(new User { Id = acceptedUser, Email = null, DisplayName = "", CreatedAt = Now });
            db.Users.Add(new User { Id = memberUser, Email = "member@example.test", DisplayName = "Member", CreatedAt = Now });
            db.ProjectMembers.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = restored.Project, UserId = memberUser, Role = MemberRole.Owner, JoinedAt = Now.AddDays(1) });
            foreach (var (id, user) in new[] { (acceptedInvitation, acceptedUser), (memberInvitation, memberUser) })
            {
                var invitation = db.Invitations.Single(i => i.Id == id);
                invitation.AcceptedAt = Now.AddDays(1);
                invitation.AcceptedUserId = user;
            }
            return 0;
        });

        var run = Cleanup.Run("replay", restored.Path, replaced.Path);

        Assert.True(run.Exit == 0, run.Text);
        Assert.Equal(0, Count(restored.Path, $"SELECT COUNT(*) FROM Invitations WHERE Id = '{lateInvitation}' COLLATE NOCASE"));
        Assert.Equal(0, Count(restored.Path, "SELECT COUNT(*) FROM SignInTokens WHERE TokenHash = 'tok-late'"));
        Assert.Equal($"invitation:{lateInvitation}", Text(restored.Path, $"SELECT Details FROM AuditEvents WHERE Action = 'invitation_created' AND Details LIKE 'invitation:{lateInvitation}%'"));
        Assert.Equal(0, Count(restored.Path, $"SELECT COUNT(*) FROM JoinRequests WHERE Id = '{lateRequest}' COLLATE NOCASE"));
        Assert.Equal(0, Count(restored.Path, $"SELECT COUNT(*) FROM AuditEvents WHERE Details LIKE 'request:{lateRequest}%'"));
        // Invitations the replaced database still has are kept.
        Assert.Equal(1, Count(restored.Path, $"SELECT COUNT(*) FROM Invitations WHERE Id = '{restored.InvitationToRevoke}' COLLATE NOCASE AND RevokedAt IS NULL"));
        // The pending invitation accepted by someone with no membership is closed; the member's stays as it was.
        Assert.Equal(1, Count(restored.Path, $"SELECT COUNT(*) FROM Invitations WHERE Id = '{acceptedInvitation}' COLLATE NOCASE AND RevokedAt IS NOT NULL AND AcceptedAt IS NULL"));
        Assert.Equal(1, Count(restored.Path, $"SELECT COUNT(*) FROM Invitations WHERE Id = '{memberInvitation}' COLLATE NOCASE AND RevokedAt IS NULL"));

        var afterFirst = Snapshot(restored.Path);
        Assert.True(Cleanup.Run("replay", restored.Path, replaced.Path).Exit == 0);
        Assert.Equal(afterFirst, Snapshot(restored.Path));
    }

    [CleanupFact]
    public void Replaying_keeps_the_join_link_as_it_was_left_after_the_copy()
    {
        using var f = new Databases();
        var restored = f.Seeded("restored");
        f.WithDb(restored.Path, db =>
        {
            var project = db.Projects.Single(p => p.Id == restored.Project);
            project.AskToJoinEnabled = true;
            project.JoinCode = "old-code-aaaa";
            return 0;
        });
        var replaced = f.CopyOf(restored, "replaced");
        f.WithDb(replaced.Path, db =>
        {
            // Turned off and renewed after the copy.
            var project = db.Projects.Single(p => p.Id == restored.Project);
            project.AskToJoinEnabled = false;
            project.JoinCode = "new-code-bbbb";
            return 0;
        });

        var run = Cleanup.Run("replay", restored.Path, replaced.Path);

        Assert.True(run.Exit == 0, run.Text);
        Assert.Equal("0|new-code-bbbb", Text(restored.Path, $"SELECT AskToJoinEnabled || '|' || JoinCode FROM Projects WHERE Id = '{restored.Project}' COLLATE NOCASE"));
    }

    [CleanupFact]
    public void Replaying_into_a_copy_from_before_the_summary_tables_existed_still_works()
    {
        using var f = new Databases();
        var restored = f.Seeded("restored");
        var replaced = f.CopyOf(restored, "replaced");
        f.WithDb(replaced.Path, db =>
        {
            db.ProjectMembers.RemoveRange(db.ProjectMembers.Where(m => m.UserId == restored.RemovedOwner));
            db.AuditEvents.Add(Audit("member_removed", restored.Consultant, restored.Project, $"user:{restored.RemovedOwner}", Now.AddDays(1)));
            return 0;
        });
        Assert.True(Cleanup.Run("delete-person", replaced.Path, restored.A.ToString()).Exit == 0);
        // The copy from an older build: the summary tables are not there.
        Exec(restored.Path, "DROP TABLE SummaryCorrectionTranslations; DROP TABLE SummaryReactions; DROP TABLE SummaryStatementSpeakers;");

        var run = Cleanup.Run("replay", restored.Path, replaced.Path);

        Assert.True(run.Exit == 0, run.Text);
        Assert.Equal(0, Count(restored.Path, $"SELECT COUNT(*) FROM ProjectMembers WHERE UserId = '{restored.RemovedOwner}' COLLATE NOCASE"));
        Assert.Equal("1||en", Text(restored.Path, $"SELECT (Email IS NULL) || '|' || DisplayName || '|' || UiLanguage FROM Users WHERE Id = '{restored.A}' COLLATE NOCASE"));
        // The stand-ins were temporary: the database still has no such tables.
        Assert.Equal(0, Count(restored.Path, "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('SummaryReactions', 'SummaryStatementSpeakers', 'SummaryCorrectionTranslations')"));
        // A person can be deleted from such a copy directly, too.
        Assert.True(Cleanup.Run("delete-person", restored.Path, restored.B.ToString()).Exit == 0);
    }

    [CleanupFact]
    public void Replaying_lists_what_it_cannot_repeat_and_exits_with_3()
    {
        using var f = new Databases();
        var restored = f.Seeded("restored");
        var replaced = f.CopyOf(restored, "replaced");
        var project = Guid.NewGuid();
        f.WithDb(replaced.Path, db =>
        {
            db.AuditEvents.Add(Audit("project_deleted_by_hand", null, null, $"project:{project}", Now.AddDays(1)));
            db.AuditEvents.Add(Audit("records_deleted_by_hand", null, null, $"user:{restored.B}", Now.AddDays(2)));
            // A member removal is still repeated while the list is printed.
            db.ProjectMembers.RemoveRange(db.ProjectMembers.Where(m => m.UserId == restored.RemovedOwner));
            db.AuditEvents.Add(Audit("member_removed", restored.Consultant, restored.Project, $"user:{restored.RemovedOwner}", Now.AddDays(1)));
            return 0;
        });

        var run = Cleanup.Run("replay", restored.Path, replaced.Path);

        Assert.Equal(3, run.Exit);
        Assert.Contains($"project_deleted_by_hand  project:{project}", run.Text);
        Assert.Contains($"records_deleted_by_hand  user:{restored.B}", run.Text);
        // Entries both databases already hold happened before the copy and are not listed.
        Assert.DoesNotContain(restored.EarlierProject.ToString(), run.Text);
        Assert.Equal(0, Count(restored.Path, $"SELECT COUNT(*) FROM ProjectMembers WHERE UserId = '{restored.RemovedOwner}' COLLATE NOCASE"));
    }

    [CleanupFact]
    public void Replaying_with_a_file_that_is_not_a_database_fails_and_changes_nothing()
    {
        using var f = new Databases();
        var restored = f.Seeded("restored");
        var notADatabase = Path.Combine(f.Folder, "replaced.db");
        File.WriteAllText(notADatabase, "this is not a database");
        var before = FileHash(restored.Path);

        var run = Cleanup.Run("replay", restored.Path, notADatabase);

        Assert.True(run.Exit != 0 && run.Exit != 3, run.Text);
        Assert.Equal(before, FileHash(restored.Path));
        Assert.True(Cleanup.Run("replay", restored.Path, restored.Path).Exit != 0);
        Assert.Equal(before, FileHash(restored.Path));
    }

    // ---- the data every test starts from ----

    private static AuditEvent Audit(string action, Guid? actor, Guid? project, string? details, DateTime at) => new()
    {
        Id = Guid.NewGuid(), Action = action, ActorUserId = actor, ProjectId = project, Details = details, CreatedAt = at,
    };

    // One project with the consultant, the person to delete (A, who has data of every
    // kind), a bystander with the same kinds of data (B), and a few more people and
    // requests for the replay. All ids are kept so the tests can look for them.
    private sealed class World(string path)
    {
        public string Path { get; } = path;
        public Guid Consultant, Project, A, B, RemovedOwner, ReAddedOwner, EarlierProject;
        public Guid MessageA, MessageB;
        public Guid InvitationAccepted, InvitationByEmail, InvitationB, InvitationToRevoke;
        public Guid JoinRequestA, JoinRequestB, JoinRequestToReject, JoinRequestToDelete, JoinRequestToKeep;
        public Guid DraftApproved, DraftAnswering, DraftReady, DraftOtherConversation;
    }

    private sealed class Databases : IDisposable
    {
        public string Folder { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "idr-cleanup-" + Guid.NewGuid().ToString("N"));

        public Databases() => Directory.CreateDirectory(Folder);

        public void Dispose()
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(Folder, true);
        }

        public World Seeded(string name)
        {
            var w = new World(System.IO.Path.Combine(Folder, name + ".db"));
            using (var db = Open(w.Path))
            {
                db.Database.Migrate();
                Fill(db, w);
            }
            SqliteConnection.ClearAllPools();
            return w;
        }

        // The same database under another name, as a restored copy and the database it replaced.
        public World CopyOf(World original, string name)
        {
            SqliteConnection.ClearAllPools();
            var path = System.IO.Path.Combine(Folder, name + ".db");
            File.Copy(original.Path, path);
            var copy = new World(path);
            foreach (var field in typeof(World).GetFields())
                field.SetValue(copy, field.GetValue(original));
            return copy;
        }

        public void WithDb(string path, Func<AppDbContext, int> change)
        {
            using (var db = Open(path))
            {
                change(db);
                db.SaveChanges();
            }
            SqliteConnection.ClearAllPools();
        }

        private static AppDbContext Open(string path) =>
            new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={path}").Options);

        private static void Fill(AppDbContext db, World w)
        {
            User NewUser(string? email, string name, bool consultant = false) => new()
            {
                Id = Guid.NewGuid(), Email = email, DisplayName = name, UiLanguage = "tr", IsConsultant = consultant, CreatedAt = Now.AddDays(-30),
            };
            var consultant = NewUser("burak@example.test", "Burak", true);
            var a = NewUser("a@example.test", "A");
            var b = NewUser("b@example.test", "B");
            var removed = NewUser("removed@example.test", "Removed");
            var readded = NewUser("readded@example.test", "Re-added");
            db.Users.AddRange(consultant, a, b, removed, readded);
            w.Consultant = consultant.Id; w.A = a.Id; w.B = b.Id; w.RemovedOwner = removed.Id; w.ReAddedOwner = readded.Id;

            var project = new Project
            {
                Id = Guid.NewGuid(), TitleEn = "Meals", TitleTr = "Yemek", IntroEn = "i", IntroTr = "i", Status = "Active",
                CreatedAt = Now.AddDays(-30), CreatedById = consultant.Id,
            };
            db.Projects.Add(project);
            w.Project = project.Id;
            foreach (var (user, role) in new[] { (consultant, MemberRole.Consultant), (a, MemberRole.Owner), (b, MemberRole.Owner), (removed, MemberRole.Owner), (readded, MemberRole.Owner) })
                db.ProjectMembers.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = project.Id, UserId = user.Id, Role = role, JoinedAt = Now.AddDays(-20) });

            // Sessions, sign-in links and invitations: two kinds for A (accepted, and one to the same address).
            foreach (var user in new[] { a, a, b })
                db.UserSessions.Add(new UserSession
                {
                    Id = Guid.NewGuid(), UserId = user.Id, CreatedAt = Now.AddDays(-2), ExpiresAt = Now.AddDays(28), LastSeenAt = Now,
                    Device = "Phone of " + user.DisplayName, IpAddress = "203.0.113.7",
                });
            Invitation Invite(string email, Guid? accepted) => new()
            {
                Id = Guid.NewGuid(), ProjectId = project.Id, Email = email, DisplayName = email, CreatedById = consultant.Id,
                CreatedAt = Now.AddDays(-25), ExpiresAt = Now.AddDays(5), AcceptedAt = accepted is null ? null : Now.AddDays(-24), AcceptedUserId = accepted,
            };
            var invAccepted = Invite("a@example.test", a.Id);
            var invByEmail = Invite("a@example.test", null);
            var invB = Invite("b@example.test", b.Id);
            var invRevoke = Invite("later@example.test", null);
            db.Invitations.AddRange(invAccepted, invByEmail, invB, invRevoke);
            w.InvitationAccepted = invAccepted.Id; w.InvitationByEmail = invByEmail.Id; w.InvitationB = invB.Id; w.InvitationToRevoke = invRevoke.Id;
            SignInToken Token(string hash, Guid? user, Guid? invitation) => new()
            {
                Id = Guid.NewGuid(), TokenHash = hash, Purpose = user is null ? TokenPurpose.Invitation : TokenPurpose.SignIn,
                UserId = user, InvitationId = invitation, CreatedAt = Now.AddDays(-2), ExpiresAt = Now.AddDays(1),
            };
            db.SignInTokens.AddRange(Token("tok-a", a.Id, null), Token("tok-a-inv", null, invAccepted.Id), Token("tok-b", b.Id, null), Token("tok-b-inv", null, invB.Id));

            // Join requests: A's and B's are linked to their accounts; the others to no account.
            JoinRequest Request(Guid? user, JoinRequestState state) => new()
            {
                Id = Guid.NewGuid(), ProjectId = project.Id, Name = "Typed name", UncheckedEmail = "typed@example.test", SecretHash = "secret-hash",
                Device = "Browser", IpAddress = "203.0.113.9", CreatedAt = Now.AddDays(-26), ExpiresAt = Now.AddDays(4), State = state, UserId = user,
                DecidedAt = user is null ? null : Now.AddDays(-25), DecidedById = user is null ? null : consultant.Id,
            };
            var requestA = Request(a.Id, JoinRequestState.Approved);
            var requestB = Request(b.Id, JoinRequestState.Approved);
            var toReject = Request(null, JoinRequestState.Pending);
            var toDelete = Request(null, JoinRequestState.Pending);
            var toKeep = Request(null, JoinRequestState.Pending);
            db.JoinRequests.AddRange(requestA, requestB, toReject, toDelete, toKeep);
            w.JoinRequestA = requestA.Id; w.JoinRequestB = requestB.Id; w.JoinRequestToReject = toReject.Id;
            w.JoinRequestToDelete = toDelete.Id; w.JoinRequestToKeep = toKeep.Id;

            // Conversations, messages and the Lead's drafts.
            Conversation Talk(int number, ConversationState state) => new()
            {
                Id = Guid.NewGuid(), ProjectId = project.Id, Number = number, State = state, StartedAt = Now.AddDays(-10), StartedById = consultant.Id,
            };
            var first = Talk(1, ConversationState.Active);
            var second = Talk(2, ConversationState.Finished);
            db.Conversations.AddRange(first, second);
            Message Say(Conversation c, int sequence, Guid? author, string text) => new()
            {
                Id = Guid.NewGuid(), ConversationId = c.Id, Sequence = sequence, AuthorId = author, Text = text, CreatedAt = Now.AddDays(-5),
                AuthorKind = author is null ? MessageAuthorKind.Assistant : MessageAuthorKind.Person,
            };
            var messageA = Say(first, 1, a.Id, "A says we sell home meals");
            var messageB = Say(first, 2, b.Id, "B agrees");
            var assistant = Say(first, 3, null, "Published reply");
            var messageB2 = Say(second, 1, b.Id, "B in the old talk");
            db.Messages.AddRange(messageA, messageB, assistant, messageB2);
            w.MessageA = messageA.Id; w.MessageB = messageB.Id;
            foreach (var m in new[] { messageA, messageB })
                db.MessageTranslations.Add(new MessageTranslation
                {
                    Id = Guid.NewGuid(), MessageId = m.Id, Language = "tr", State = TranslationState.Done, Text = "translated " + m.Text,
                    CreatedAt = Now.AddDays(-5), UpdatedAt = Now.AddDays(-5),
                });
            LeadDraft Draft(Conversation c, LeadDraftState state, Guid? answers, string? text, string? original) => new()
            {
                Id = Guid.NewGuid(), ProjectId = project.Id, ConversationId = c.Id, State = state, Trigger = LeadDraftTrigger.OwnerMessage,
                AnswersMessageId = answers, Text = text, OriginalText = original, PromptVersion = "v1", CreatedAt = Now.AddDays(-5), UpdatedAt = Now.AddDays(-5),
            };
            // Approved, answering B, published as the assistant's message, with A's name on it as requester and decider.
            var approved = Draft(first, LeadDraftState.Approved, messageB.Id, "published", "model text quoting A");
            approved.RequestedById = a.Id; approved.DecidedById = a.Id; approved.PublishedMessageId = assistant.Id;
            var answering = Draft(first, LeadDraftState.Rejected, messageA.Id, "answer to A", "answer to A");
            var ready = Draft(first, LeadDraftState.Ready, null, "waiting draft", "waiting draft");
            var other = Draft(second, LeadDraftState.Ready, null, "text", "model text");
            db.LeadDrafts.AddRange(approved, answering, ready, other);
            w.DraftApproved = approved.Id; w.DraftAnswering = answering.Id; w.DraftReady = ready.Id; w.DraftOtherConversation = other.Id;

            // The summary: a statement with a reaction and a "said by" for A and for B.
            var statement = new SummaryStatement
            {
                Id = Guid.NewGuid(), ProjectId = project.Id, Group = SummaryGroup.Early, TextEn = "They sell meals", TextTr = "Yemek satarlar",
                Source = SummarySource.Discussion, Version = 1, CreatedById = consultant.Id, CreatedAt = Now.AddDays(-4), UpdatedAt = Now.AddDays(-4),
            };
            db.SummaryStatements.Add(statement);
            foreach (var user in new[] { a, b })
            {
                var reaction = new SummaryReaction
                {
                    Id = Guid.NewGuid(), StatementId = statement.Id, UserId = user.Id, Kind = SummaryReactionKind.NotRight,
                    Correction = "Correction by " + user.DisplayName, CorrectionLanguage = "en", StatementVersion = 1, CreatedAt = Now.AddDays(-3), UpdatedAt = Now.AddDays(-3),
                };
                db.SummaryReactions.Add(reaction);
                db.SummaryCorrectionTranslations.Add(new SummaryCorrectionTranslation
                {
                    Id = Guid.NewGuid(), ReactionId = reaction.Id, Language = "tr", State = TranslationState.Done,
                    Text = (user == a ? "translation-of-a" : "translation-of-b"), Attempts = 1, CreatedAt = Now.AddDays(-3), UpdatedAt = Now.AddDays(-3),
                });
                db.SummaryStatementSpeakers.Add(new SummaryStatementSpeaker { StatementId = statement.Id, UserId = user.Id });
            }

            // The log of actions: what each person did, what Burak did about them, and the requests' own entries.
            foreach (var user in new[] { a, b })
            {
                db.AuditEvents.Add(Audit("sign_in", user.Id, null, null, Now.AddDays(-2)));
                db.AuditEvents.Add(Audit("member_added", consultant.Id, project.Id, $"user:{user.Id} to:hash{user.DisplayName}", Now.AddDays(-20)));
            }
            db.AuditEvents.Add(Audit("invitation_created", consultant.Id, project.Id, $"invitation:{invByEmail.Id} to:hashA2", Now.AddDays(-25)));
            foreach (var request in new[] { requestA, requestB, toDelete })
            {
                db.AuditEvents.Add(Audit("join_requested", null, project.Id, $"request:{request.Id}", Now.AddDays(-26)));
                db.AuditEvents.Add(Audit("join_request_approved", consultant.Id, project.Id, $"request:{request.Id} user:{request.UserId}", Now.AddDays(-25)));
            }
            // A deletion by hand made before the copy: both databases hold it, so it is never listed.
            w.EarlierProject = Guid.NewGuid();
            db.AuditEvents.Add(Audit("project_deleted_by_hand", null, null, $"project:{w.EarlierProject}", Now.AddDays(-3)));
            db.SaveChanges();
        }
    }

    // ---- the Lead's summary suggestions ----

    private sealed record Suggestions(Guid Run, Guid Approved, Guid ReadyCitingA, Guid ReadyCitingB, Guid Statement);

    // A run requested by A, an approved suggestion decided by A and a ready one, both citing A's
    // message, a ready one citing only B's message (in the same conversation), and a statement
    // that rests on A's message.
    private static Suggestions SeedSuggestions(Databases f, World w)
    {
        Suggestions? seeded = null;
        f.WithDb(w.Path, db =>
        {
            var conversation = db.Conversations.First(c => c.ProjectId == w.Project && c.Number == 1);
            var statement = db.SummaryStatements.First(x => x.ProjectId == w.Project);
            var run = new SummaryProposalRun
            {
                Id = Guid.NewGuid(), ProjectId = w.Project, ConversationId = conversation.Id, RequestedById = w.A,
                State = SummaryProposalRunState.Done, PromptVersion = "v1", SeenSequence = 3, CreatedAt = Now, UpdatedAt = Now,
            };
            SummaryProposal Proposal(SummaryProposalState state, int position, string text, string original) => new()
            {
                Id = Guid.NewGuid(), RunId = run.Id, ProjectId = w.Project, Position = position, Action = SummaryProposalAction.Add,
                Group = SummaryGroup.Early, TextEn = text, TextTr = text, OriginalTextEn = original, OriginalTextTr = original,
                State = state, CreatedAt = Now,
            };
            var approved = Proposal(SummaryProposalState.Approved, 0, "approved wording", "model wording quoting A");
            approved.DecidedById = w.A;
            var readyA = Proposal(SummaryProposalState.Ready, 1, "ready citing A", "ready citing A");
            var readyB = Proposal(SummaryProposalState.Ready, 2, "ready citing B", "ready citing B");
            db.SummaryProposalRuns.Add(run);
            db.SummaryProposals.AddRange(approved, readyA, readyB);
            db.SaveChanges();
            db.SummaryProposalSources.AddRange(
                new SummaryProposalSource { ProposalId = approved.Id, MessageId = w.MessageA },
                new SummaryProposalSource { ProposalId = readyA.Id, MessageId = w.MessageA },
                new SummaryProposalSource { ProposalId = readyB.Id, MessageId = w.MessageB });
            db.SummaryStatementSources.Add(new SummaryStatementSource { StatementId = statement.Id, MessageId = w.MessageA });
            seeded = new Suggestions(run.Id, approved.Id, readyA.Id, readyB.Id, statement.Id);
            return 0;
        });
        return seeded!;
    }

    [CleanupFact]
    public void Deleting_a_person_with_their_messages_removes_the_suggestions_that_may_quote_them()
    {
        using var f = new Databases();
        var w = f.Seeded("db");
        var s = SeedSuggestions(f, w);

        var run = Cleanup.Run("delete-person", w.Path, w.A.ToString(), "--with-messages");

        Assert.True(run.Exit == 0, run.Text);
        // Not approved, in a conversation the person wrote in: gone, with or without a cited message of theirs.
        Assert.Equal(0, Count(w.Path, $"SELECT COUNT(*) FROM SummaryProposals WHERE lower(Id) IN ('{s.ReadyCitingA}', '{s.ReadyCitingB}')"));
        // Approved: stays with the approved wording, and the model's original is set to it.
        Assert.Equal("approved wording|approved wording|1", Text(w.Path,
            $"SELECT OriginalTextEn || '|' || TextEn || '|' || (DecidedById IS NULL) FROM SummaryProposals WHERE Id = '{s.Approved}' COLLATE NOCASE"));
        Assert.Equal(0, Count(w.Path, $"SELECT COUNT(*) FROM SummaryProposalSources WHERE MessageId = '{w.MessageA}' COLLATE NOCASE"));
        Assert.Equal(0, Count(w.Path, $"SELECT COUNT(*) FROM SummaryProposalSources WHERE ProposalId IN (SELECT Id FROM SummaryProposals WHERE State <> 'Approved')"));
        Assert.Equal(0, Count(w.Path, "SELECT COUNT(*) FROM SummaryStatementSources"));
        Assert.Equal(1, Count(w.Path, $"SELECT COUNT(*) FROM SummaryProposalRuns WHERE Id = '{s.Run}' COLLATE NOCASE AND RequestedById IS NULL"));
        Assert.Equal("ok", Text(w.Path, "PRAGMA integrity_check"));
    }

    [CleanupFact]
    public void Deleting_a_person_who_keeps_their_messages_removes_the_waiting_suggestions_of_their_projects()
    {
        using var f = new Databases();
        var w = f.Seeded("db");
        var s = SeedSuggestions(f, w);

        var run = Cleanup.Run("delete-person", w.Path, w.A.ToString());

        Assert.True(run.Exit == 0, run.Text);
        Assert.Equal(0, Count(w.Path, $"SELECT COUNT(*) FROM SummaryProposals WHERE lower(Id) IN ('{s.ReadyCitingA}', '{s.ReadyCitingB}')"));
        Assert.Equal("approved wording|approved wording|1", Text(w.Path,
            $"SELECT OriginalTextEn || '|' || TextEn || '|' || (DecidedById IS NULL) FROM SummaryProposals WHERE Id = '{s.Approved}' COLLATE NOCASE"));
        // The messages stay, so the links to them stay.
        Assert.Equal(1, Count(w.Path, $"SELECT COUNT(*) FROM SummaryStatementSources WHERE MessageId = '{w.MessageA}' COLLATE NOCASE"));
        Assert.Equal(1, Count(w.Path, $"SELECT COUNT(*) FROM SummaryProposalSources WHERE ProposalId = '{s.Approved}' COLLATE NOCASE"));
        Assert.Equal(1, Count(w.Path, $"SELECT COUNT(*) FROM SummaryProposalRuns WHERE Id = '{s.Run}' COLLATE NOCASE AND RequestedById IS NULL"));
        Assert.Equal("ok", Text(w.Path, "PRAGMA integrity_check"));
    }

    [CleanupFact]
    public void Deleting_a_person_already_removed_from_the_project_still_removes_the_waiting_suggestions_of_where_they_reacted()
    {
        using var f = new Databases();
        var w = f.Seeded("db");
        var s = SeedSuggestions(f, w);
        // Removed in the app: the membership goes, the reactions stay.
        Exec(w.Path, $"DELETE FROM ProjectMembers WHERE UserId = '{w.A}' COLLATE NOCASE");

        var run = Cleanup.Run("delete-person", w.Path, w.A.ToString());

        Assert.True(run.Exit == 0, run.Text);
        Assert.Equal(0, Count(w.Path, $"SELECT COUNT(*) FROM SummaryProposals WHERE lower(Id) IN ('{s.ReadyCitingA}', '{s.ReadyCitingB}')"));
        Assert.Equal(1, Count(w.Path, $"SELECT COUNT(*) FROM SummaryProposals WHERE Id = '{s.Approved}' COLLATE NOCASE"));
    }

    // ---- the specialists' runs ----

    private sealed record Runs(Guid InProject, Guid OtherProject, Guid UnapprovedDraft);

    // A run in A's project that cites A's message (requested by A), and a run in another project A
    // is not part of (also requested by A), which stays.
    private static Runs SeedAgentRuns(Databases f, World w)
    {
        Runs? seeded = null;
        f.WithDb(w.Path, db =>
        {
            var conversation = db.Conversations.First(c => c.ProjectId == w.Project && c.Number == 1);
            var other = new Project
            {
                Id = Guid.NewGuid(), TitleEn = "Other", TitleTr = "Diger", IntroEn = "i", IntroTr = "i", Status = "Active",
                CreatedAt = Now.AddDays(-30), CreatedById = w.Consultant,
            };
            var otherConversation = new Conversation
            {
                Id = Guid.NewGuid(), ProjectId = other.Id, Number = 1, State = ConversationState.Active, StartedAt = Now.AddDays(-10), StartedById = w.Consultant,
            };
            db.Projects.Add(other);
            db.Conversations.Add(otherConversation);
            db.SaveChanges();
            AgentRun Run(Guid project, Guid conversationId) => new()
            {
                Id = Guid.NewGuid(), ProjectId = project, ConversationId = conversationId, Role = AgentRole.ClarityReviewer,
                Trigger = AgentRunTrigger.Consultant, RequestedById = w.A, State = AgentRunState.Done, PromptVersion = "v1",
                ResultJson = "{}", SeenSequence = 3, CreatedAt = Now, UpdatedAt = Now,
            };
            var inProject = Run(w.Project, conversation.Id);
            var elsewhere = Run(other.Id, otherConversation.Id);
            db.AgentRuns.AddRange(inProject, elsewhere);
            db.SaveChanges();
            db.AgentRunSources.Add(new AgentRunSource { RunId = inProject.Id, MessageId = w.MessageA });
            // A draft made from the run (Send to my queue) and rejected: not approved, it still holds the run's text. (The
            // conversation already has its one open draft.)
            var draft = new LeadDraft
            {
                Id = Guid.NewGuid(), ProjectId = w.Project, ConversationId = conversation.Id, State = LeadDraftState.Rejected,
                Trigger = LeadDraftTrigger.Specialist, AgentRunId = inProject.Id, RequestedById = w.Consultant,
                PromptVersion = "v1", Text = "A suggested question.", OriginalText = "A suggested question.",
                CreatedAt = Now, UpdatedAt = Now,
            };
            db.LeadDrafts.Add(draft);
            seeded = new Runs(inProject.Id, elsewhere.Id, draft.Id);
            return 0;
        });
        return seeded!;
    }

    [CleanupFact]
    public void Deleting_a_person_with_their_messages_removes_the_runs_of_their_conversations_and_keeps_others()
    {
        using var f = new Databases();
        var w = f.Seeded("db");
        var s = SeedAgentRuns(f, w);

        var run = Cleanup.Run("delete-person", w.Path, w.A.ToString(), "--with-messages");

        Assert.True(run.Exit == 0, run.Text);
        Assert.Equal(0, Count(w.Path, $"SELECT COUNT(*) FROM AgentRuns WHERE Id = '{s.InProject}' COLLATE NOCASE"));
        Assert.Equal(0, Count(w.Path, "SELECT COUNT(*) FROM AgentRunSources"));
        Assert.Equal(1, Count(w.Path, $"SELECT COUNT(*) FROM AgentRuns WHERE Id = '{s.OtherProject}' COLLATE NOCASE AND RequestedById IS NULL"));
        Assert.Equal("ok", Text(w.Path, "PRAGMA integrity_check"));
    }

    [CleanupFact]
    public void Deleting_a_person_who_keeps_their_messages_removes_the_runs_of_their_projects_only()
    {
        using var f = new Databases();
        var w = f.Seeded("db");
        var s = SeedAgentRuns(f, w);

        var run = Cleanup.Run("delete-person", w.Path, w.A.ToString());

        Assert.True(run.Exit == 0, run.Text);
        Assert.Equal(0, Count(w.Path, $"SELECT COUNT(*) FROM AgentRuns WHERE Id = '{s.InProject}' COLLATE NOCASE"));
        Assert.Equal(0, Count(w.Path, "SELECT COUNT(*) FROM AgentRunSources"));
        // Another project: the run stays, and A is no longer named as who asked.
        Assert.Equal(1, Count(w.Path, $"SELECT COUNT(*) FROM AgentRuns WHERE Id = '{s.OtherProject}' COLLATE NOCASE AND RequestedById IS NULL"));
        // The draft made from a removed run goes with it.
        Assert.Equal(0, Count(w.Path, $"SELECT COUNT(*) FROM LeadDrafts WHERE Id = '{s.UnapprovedDraft}' COLLATE NOCASE"));
        Assert.Equal("ok", Text(w.Path, "PRAGMA integrity_check"));
    }

    // ---- deletions made inside the app, repeated after a restore ----

    // The database of a running app, written to a file, as a restored copy or a replaced database.
    private static void Snapshot(RoomsFactory app, string path) => app.WithDb(db =>
        db.Database.ExecuteSql($"VACUUM INTO {path}"));

    [CleanupFact]
    public async Task Replaying_repeats_a_project_and_a_person_deleted_in_the_app()
    {
        using var f = new Databases();
        using var app = new RoomsFactory();
        var kept = app.SeedEverything("kept");
        var gone = app.SeedEverything("gone");
        var restored = Path.Combine(f.Folder, "restored.db");
        var replaced = Path.Combine(f.Folder, "replaced.db");
        var burak = await app.ConsultantSignedIn();
        Snapshot(app, restored);

        var project = await burak.Post($"/consultant/projects/{gone.Project}/delete", new { confirmName = gone.Title });
        var person = await burak.Post($"/consultant/people/{kept.Owner}/delete", new { confirmName = "Owner kept", withMessages = true });
        Assert.True(project.IsSuccessStatusCode && person.IsSuccessStatusCode);
        Snapshot(app, replaced);

        var run = Cleanup.Run("replay", restored, replaced);

        Assert.True(run.Exit == 0, run.Text);
        Assert.Equal(0, Count(restored, $"SELECT COUNT(*) FROM Projects WHERE Id = '{gone.Project}' COLLATE NOCASE"));
        Assert.Equal(0, Count(restored, $"SELECT COUNT(*) FROM Messages WHERE ConversationId = '{gone.Conversation}' COLLATE NOCASE"));
        Assert.Equal(1, Count(restored, $"SELECT COUNT(*) FROM Projects WHERE Id = '{kept.Project}' COLLATE NOCASE"));
        Assert.Equal(0, Count(restored, $"SELECT COUNT(*) FROM Users WHERE Id = '{kept.Owner}' COLLATE NOCASE"));
        Assert.Equal($"project:{gone.Project}", Text(restored, "SELECT Details FROM AuditEvents WHERE Action = 'project_deleted'"));
        Assert.Equal(0, Count(restored, "SELECT COUNT(*) FROM pragma_foreign_key_check"));

        var afterFirst = Snapshot(restored);
        var second = Cleanup.Run("replay", restored, replaced);
        Assert.True(second.Exit == 0, second.Text);
        Assert.Equal(afterFirst, Snapshot(restored));
    }

    [CleanupFact]
    public async Task Replaying_repeats_a_project_deletion_on_a_copy_from_before_questions_existed()
    {
        using var f = new Databases();
        using var app = new RoomsFactory();
        var gone = app.SeedEverything("gone");
        var restored = Path.Combine(f.Folder, "restored.db");
        var replaced = Path.Combine(f.Folder, "replaced.db");
        var burak = await app.ConsultantSignedIn();
        var current = Path.Combine(f.Folder, "current.db");
        Snapshot(app, current);
        var deleted = await burak.Post($"/consultant/projects/{gone.Project}/delete", new { confirmName = gone.Title });
        Assert.True(deleted.IsSuccessStatusCode);
        Snapshot(app, replaced);
        BuildOlderCopy(current, restored, "20261210165753_AddLeadDraftAgentRunId");
        Assert.Equal(0, Count(restored, "SELECT COUNT(*) FROM pragma_table_info('Messages') WHERE name = 'AnswersOptionId'"));
        Assert.Equal(1, Count(restored, "SELECT COUNT(*) FROM Projects"));

        var run = Cleanup.Run("replay", restored, replaced);

        Assert.True(run.Exit == 0, run.Text);
        Assert.Equal(0, Count(restored, "SELECT COUNT(*) FROM Projects"));
        Assert.Equal(0, Count(restored, "SELECT COUNT(*) FROM Messages"));
        Assert.Equal(0, Count(restored, "SELECT COUNT(*) FROM pragma_foreign_key_check"));
    }

    // A database as an older build left it: migrated up to `migration`, holding the rows of `from`
    // in the tables and columns that build had.
    private static void BuildOlderCopy(string from, string path, string migration)
    {
        using (var old = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={path}").Options))
            old.GetService<IMigrator>().Migrate(migration);
        SqliteConnection.ClearAllPools();
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false, ForeignKeys = false }.ToString());
        connection.Open();
        List<string> Read(string sql)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            using var reader = command.ExecuteReader();
            var values = new List<string>();
            while (reader.Read()) values.Add(reader.GetString(0));
            return values;
        }
        void Run(string sql)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }
        Run($"ATTACH DATABASE '{from}' AS source");
        foreach (var table in Read("SELECT name FROM main.sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' AND name NOT GLOB '__*'"))
        {
            var columns = string.Join(", ", Read($"SELECT '\"' || name || '\"' FROM pragma_table_info('{table}', 'main')"));
            Run($"INSERT INTO main.\"{table}\" ({columns}) SELECT {columns} FROM source.\"{table}\"");
        }
    }

    [CleanupFact]
    public void Deleting_a_person_removes_the_output_drafts_of_their_projects_and_keeps_approved_versions()
    {
        using var f = new Databases();
        var w = f.Seeded("db");
        f.WithDb(w.Path, db =>
        {
            OutputVersion Version(int number, OutputState state) => new()
            {
                Id = Guid.NewGuid(), ProjectId = w.Project, Kind = OutputKind.IdeaSnapshot, Number = number,
                ContentJson = "{}", State = state, CreatedById = w.Consultant, CreatedAt = Now,
            };
            db.OutputVersions.AddRange(Version(1, OutputState.Approved), Version(2, OutputState.Draft), Version(3, OutputState.Rejected));
            return db.SaveChanges();
        });

        var run = Cleanup.Run("delete-person", w.Path, w.A.ToString());

        Assert.True(run.Exit == 0, run.Text);
        Assert.Equal(1, Count(w.Path, "SELECT COUNT(*) FROM OutputVersions"));
        Assert.Equal("Approved", Text(w.Path, "SELECT State FROM OutputVersions"));
    }

    // ---- reading a database and running the script ----

    private static SqliteConnection Connect(string path)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        connection.Open();
        return connection;
    }

    private static string Text(string path, string sql)
    {
        using var connection = Connect(path);
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToString(command.ExecuteScalar()) ?? "";
    }

    private static void Exec(string path, string sql)
    {
        using var connection = Connect(path);
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static long Count(string path, string sql) => long.Parse(Text(path, sql));

    private static string FileHash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    // Every row of every table, so "nothing changed" means every value, not only the counts.
    private static string Snapshot(string path)
    {
        using var connection = Connect(path);
        var tables = new List<string>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name";
            using var reader = command.ExecuteReader();
            while (reader.Read()) tables.Add(reader.GetString(0));
        }
        var text = new StringBuilder();
        foreach (var table in tables)
        {
            using var command = connection.CreateCommand();
            command.CommandText = $"SELECT * FROM \"{table}\"";
            using var reader = command.ExecuteReader();
            var rows = new List<string>();
            while (reader.Read())
            {
                var cells = new string[reader.FieldCount];
                for (var i = 0; i < cells.Length; i++)
                    cells[i] = reader.IsDBNull(i) ? "<null>" : reader.GetValue(i) is byte[] bytes ? Convert.ToHexString(bytes) : Convert.ToString(reader.GetValue(i)) ?? "";
                rows.Add(string.Join("\u001f", cells));
            }
            rows.Sort(StringComparer.Ordinal);
            text.Append(table).Append(' ').Append(rows.Count).Append('\n').Append(string.Join('\n', rows)).Append('\n');
        }
        return text.ToString();
    }

    private static class Cleanup
    {
        public static (int Exit, string Text) Run(params string[] args)
        {
            var script = Path.Combine(RepoRoot(), "deploy", "cleanup.sh");
            var start = new ProcessStartInfo("bash") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            start.ArgumentList.Add(script);
            foreach (var arg in args) start.ArgumentList.Add(arg);
            using var process = Process.Start(start)!;
            var error = process.StandardError.ReadToEndAsync();
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return (process.ExitCode, output + error.Result);
        }

        private static string RepoRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "deploy", "cleanup.sh"))) return dir.FullName;
            throw new InvalidOperationException("deploy/cleanup.sh was not found above " + AppContext.BaseDirectory);
        }
    }
}

// A [Fact] that is skipped when bash or sqlite3 is missing, unless the environment says
// they are required (CI), when the test runs and fails loudly instead.
public sealed class CleanupFactAttribute : FactAttribute
{
    public CleanupFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("CLEANUP_SCRIPT_TESTS_REQUIRED") == "1") return;
        var missing = new[] { "bash", "sqlite3" }.Where(tool => !OnPath(tool)).ToArray();
        if (missing.Length > 0)
            Skip = $"{string.Join(" and ", missing)} not found on PATH (set CLEANUP_SCRIPT_TESTS_REQUIRED=1 to require them)";
    }

    private static bool OnPath(string tool)
    {
        var names = OperatingSystem.IsWindows() ? new[] { tool + ".exe", tool + ".cmd", tool } : [tool];
        return (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Any(dir => names.Any(name => File.Exists(Path.Combine(dir, name))));
    }
}

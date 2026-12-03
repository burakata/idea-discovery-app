using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Privacy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace IdeaDiscovery.Api.Tests;

// The privacy notice's contact, and what the app forgets and copies: retention of
// sign-in and log details, old database copies, and the hourly consistent copy.
public class PrivacyTests
{
    // ---- The contact the notice names ----

    [Fact]
    public async Task The_contact_is_open_to_anyone_and_returns_the_two_settings_only()
    {
        using var f = new RoomsFactory();
        using var app = f.WithWebHostBuilder(b =>
        {
            b.UseSetting("Privacy:ControllerName", "Ada Controller");
            b.UseSetting("Privacy:ContactEmail", "privacy@rooms.test");
        });
        using var client = app.CreateClient();

        // Under /api too, as every route is.
        foreach (var path in new[] { "/privacy/contact", "/api/privacy/contact" })
        {
            var response = await client.GetAsync(path);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var properties = json.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString());
            Assert.Equal(new Dictionary<string, string?> { ["name"] = "Ada Controller", ["email"] = "privacy@rooms.test" }, properties);
        }
    }

    private static string Messages(Exception error)
    {
        var messages = new List<string>();
        for (var e = error; e is not null; e = e.InnerException) messages.Add(e.Message);
        return string.Join("\n", messages);
    }

    [Fact]
    public void A_Production_start_without_the_privacy_settings_is_refused_alongside_other_problems()
    {
        using var host = new ProductionHost(s =>
        {
            s["Privacy:ControllerName"] = null;
            s["Privacy:ContactEmail"] = null;
            s["Proxy:KnownProxy"] = null;
        });

        var message = Messages(Assert.ThrowsAny<Exception>(() => host.CreateClient()));

        Assert.Contains("Privacy:ControllerName", message);
        Assert.Contains("Privacy:ContactEmail", message);
        Assert.Contains("Proxy:KnownProxy", message);
    }

    [Theory]
    [InlineData("Privacy:ControllerName")]
    [InlineData("Privacy:ContactEmail")]
    public void Each_privacy_setting_is_required_on_its_own_outside_Development(string setting)
    {
        using var host = new ProductionHost(s => s[setting] = "  ");

        var message = Messages(Assert.ThrowsAny<Exception>(() => host.CreateClient()));

        Assert.Contains(setting, message);
    }

    // ---- Blanking sign-in and log details ----

    private static readonly DateTime Recorded = new(2026, 6, 1, 10, 0, 0, DateTimeKind.Utc);

    private static void Seed(AppDbContext db, Guid userId, Guid projectId, DateTime createdAt, string tag)
    {
        db.UserSessions.Add(new UserSession
        {
            Id = Guid.NewGuid(), UserId = userId, CreatedAt = createdAt, ExpiresAt = createdAt.AddDays(30),
            LastSeenAt = createdAt.AddHours(1), Device = "Browser " + tag, IpAddress = "203.0.113." + tag,
        });
        db.AuditEvents.Add(new AuditEvent
        {
            Id = Guid.NewGuid(), Action = "sign_in " + tag, ActorUserId = userId, ProjectId = projectId,
            Details = "details " + tag, IpAddress = "203.0.113." + tag, CreatedAt = createdAt,
        });
        db.JoinRequests.Add(new JoinRequest
        {
            Id = Guid.NewGuid(), ProjectId = projectId, Name = "Asker " + tag, UncheckedEmail = tag + "@example.test",
            SecretHash = "hash", Device = "Browser " + tag, IpAddress = "203.0.113." + tag,
            CreatedAt = createdAt, ExpiresAt = createdAt.AddHours(48), State = JoinRequestState.Pending,
        });
    }

    [Fact]
    public async Task Only_rows_older_than_30_days_lose_device_and_address_and_nothing_else_changes()
    {
        using var f = new RoomsFactory();
        var consultant = f.ConsultantId();
        var project = f.SeedProject();
        var now = f.Now;
        var conversationId = Guid.NewGuid();
        f.WithDb(db =>
        {
            Seed(db, consultant, project, now.AddDays(-31), "1");
            Seed(db, consultant, project, now.AddDays(-29), "2");
            db.Conversations.Add(new Conversation
            {
                Id = conversationId, ProjectId = project, Number = 1, State = ConversationState.Active,
                StartedAt = now.AddDays(-40), StartedById = consultant,
            });
            db.Messages.Add(new Message
            {
                Id = Guid.NewGuid(), ConversationId = conversationId, AuthorId = consultant, Sequence = 1,
                Text = "An old message", CreatedAt = now.AddDays(-40),
            });
            db.SaveChanges();
            return 0;
        });
        var before = f.WithDb(db => new
        {
            Users = db.Users.AsNoTracking().OrderBy(u => u.Id).ToList(),
            Messages = db.Messages.AsNoTracking().ToList(),
        });

        var changed = await f.WithDb(db => Retention.BlankOldPersonalDetailsAsync(db, now));

        Assert.Equal(3, changed);
        f.WithDb(db =>
        {
            var oldSession = db.UserSessions.Single(s => s.CreatedAt < now.AddDays(-30));
            Assert.Null(oldSession.Device);
            Assert.Null(oldSession.IpAddress);
            Assert.Equal(now.AddDays(-31), oldSession.CreatedAt);
            Assert.Equal(now.AddDays(-31).AddDays(30), oldSession.ExpiresAt);
            Assert.Equal(now.AddDays(-31).AddHours(1), oldSession.LastSeenAt);
            Assert.Equal(consultant, oldSession.UserId);

            var oldAudit = db.AuditEvents.Single(a => a.Action == "sign_in 1");
            Assert.Null(oldAudit.IpAddress);
            Assert.Equal("details 1", oldAudit.Details);
            Assert.Equal(consultant, oldAudit.ActorUserId);
            Assert.Equal(project, oldAudit.ProjectId);
            Assert.Equal(now.AddDays(-31), oldAudit.CreatedAt);

            var oldRequest = db.JoinRequests.Single(r => r.Name == "Asker 1");
            Assert.Null(oldRequest.Device);
            Assert.Null(oldRequest.IpAddress);
            Assert.Equal("1@example.test", oldRequest.UncheckedEmail);
            Assert.Equal(JoinRequestState.Pending, oldRequest.State);

            // A row recorded 29 days ago keeps everything.
            var newSession = db.UserSessions.Single(s => s.CreatedAt > now.AddDays(-30));
            Assert.Equal("Browser 2", newSession.Device);
            Assert.Equal("203.0.113.2", newSession.IpAddress);
            Assert.Equal("203.0.113.2", db.AuditEvents.Single(a => a.Action == "sign_in 2").IpAddress);
            var newRequest = db.JoinRequests.Single(r => r.Name == "Asker 2");
            Assert.Equal("Browser 2", newRequest.Device);
            Assert.Equal("203.0.113.2", newRequest.IpAddress);

            // Names, messages and times stay.
            Assert.Equivalent(before.Users, db.Users.AsNoTracking().OrderBy(u => u.Id).ToList());
            Assert.Equivalent(before.Messages, db.Messages.AsNoTracking().ToList());
            return 0;
        });
    }

    // ---- Deleting old copies ----

    private sealed class TempFolder : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "idr-retention-" + Guid.NewGuid().ToString("N"));
        public TempFolder() => Directory.CreateDirectory(Path);
        public string File(string name) => System.IO.Path.Combine(Path, name);
        public void Dispose()
        {
            // EF keeps its connections pooled; they hold the files open.
            SqliteConnection.ClearAllPools();
            Directory.Delete(Path, true);
        }
        public string Add(string name, DateTime lastWrite)
        {
            var path = File(name);
            System.IO.File.WriteAllText(path, "x");
            System.IO.File.SetLastWriteTimeUtc(path, lastWrite);
            return path;
        }
    }

    [Fact]
    public void Only_old_pre_update_and_rolled_back_copies_are_deleted()
    {
        using var folder = new TempFolder();
        var now = new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);
        var old = now.AddDays(-31);
        var recent = now.AddDays(-29);
        var oldPre = folder.Add("pre-update-aaaa-from-bbbb-20260101T000000Z.db", old);
        var oldPreWal = folder.Add("pre-update-aaaa-from-bbbb-20260101T000000Z.db-wal", old);
        var oldRolled = folder.Add("rolled-back-20260101T000000Z.db", old);
        var oldRolledWal = folder.Add("rolled-back-20260101T000000Z.db-wal", old);
        var recentPre = folder.Add("pre-update-cccc-from-aaaa-20261120T000000Z.db", recent);
        var recentRolled = folder.Add("rolled-back-20261120T000000Z.db", recent);
        // Old, but not a name this job may touch.
        var consistent = folder.Add("latest-consistent.db", old);
        var other = folder.Add("notes.db", old);
        var otherPre = folder.Add("pre-update-keep.txt", old);

        var deleted = Retention.DeleteOldCopies(folder.Path, now);

        Assert.Equal(2, deleted);
        Assert.All(new[] { oldPre, oldPreWal, oldRolled, oldRolledWal }, p => Assert.False(File.Exists(p), p));
        Assert.All(new[] { recentPre, recentRolled, consistent, other, otherPre }, p => Assert.True(File.Exists(p), p));
    }

    [Fact]
    public void A_missing_backups_folder_is_not_an_error()
    {
        using var folder = new TempFolder();

        Assert.Equal(0, Retention.DeleteOldCopies(folder.File("backups"), DateTime.UtcNow));
    }

    // ---- The consistent copy ----

    private static string MigratedDatabase(TempFolder folder)
    {
        var path = folder.File("idea-discovery.db");
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={path}").Options);
        db.Database.Migrate();
        db.Users.Add(new User { Id = Guid.NewGuid(), Email = "a@example.test", DisplayName = "A", CreatedAt = Recorded });
        db.Users.Add(new User { Id = Guid.NewGuid(), Email = "b@example.test", DisplayName = "B", CreatedAt = Recorded });
        db.SaveChanges();
        return path;
    }

    private static string Scalar(string file, string sql)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = file, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToString(command.ExecuteScalar())!;
    }

    [Fact]
    public void The_consistent_copy_opens_passes_the_integrity_check_and_holds_the_rows()
    {
        using var folder = new TempFolder();
        var database = MigratedDatabase(folder);
        Assert.Equal(database, Retention.DatabaseFile($"Data Source={database}"));

        var copy = Retention.MakeConsistentCopy(database);

        Assert.Equal(folder.File(Path.Combine("backups", "latest-consistent.db")), copy);
        Assert.Equal("ok", Scalar(copy, "PRAGMA integrity_check"));
        Assert.Equal("2", Scalar(copy, "SELECT COUNT(*) FROM Users"));
        // Nothing half-written is left beside it.
        Assert.Equal([copy], Directory.GetFiles(Path.GetDirectoryName(copy)!));
    }

    [Fact]
    public void A_new_copy_replaces_the_old_one_and_a_stale_temporary_file_does_not_get_in_the_way()
    {
        using var folder = new TempFolder();
        var database = MigratedDatabase(folder);
        var copy = Retention.MakeConsistentCopy(database);
        using (var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={database}").Options))
        {
            db.Users.Add(new User { Id = Guid.NewGuid(), Email = "c@example.test", DisplayName = "C", CreatedAt = Recorded });
            db.SaveChanges();
        }
        File.WriteAllText(copy + ".tmp", "left over from a crash");

        Retention.MakeConsistentCopy(database);

        Assert.Equal("3", Scalar(copy, "SELECT COUNT(*) FROM Users"));
        Assert.Equal("ok", Scalar(copy, "PRAGMA integrity_check"));
        Assert.Equal([copy], Directory.GetFiles(Path.GetDirectoryName(copy)!));
    }

    [Fact]
    public void A_database_that_is_not_a_file_gets_no_copy()
    {
        Assert.Null(Retention.DatabaseFile("Data Source=file:abc?mode=memory&cache=shared"));
        Assert.Null(Retention.DatabaseFile("Data Source=:memory:"));
        Assert.Null(Retention.DatabaseFile("Data Source=" + Path.Combine(Path.GetTempPath(), "idr-does-not-exist-" + Guid.NewGuid().ToString("N") + ".db")));
    }
}

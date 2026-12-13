using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using IdeaDiscovery.Api.Auth;
using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Mail;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace IdeaDiscovery.Api.Tests;

// Asking for a sign-in link by email: the answer never depends on the email,
// and the email goes out after the response.
public class RequestLinkTests
{
    private sealed record Sent(string To, string Subject, string Body)
    {
        public string Link => Body.Split('\n').Single(l => l.StartsWith(RoomsFactory.BaseUrl)).Trim();
        public string Token => RoomsFactory.TokenOf(Link);
        public string Code => Body.Split('\n', StringSplitOptions.TrimEntries)
            .Single(l => l.Length == 6 && l.All(char.IsAsciiDigit));
        public string WrongCode => Code == "000000" ? "000001" : "000000";
    }

    private sealed class CapturingSender : IEmailSender
    {
        public ConcurrentQueue<Sent> Messages { get; } = new();
        public int FailNext;
        public string? LastFailedBody;

        public Task SendAsync(string to, string subject, EmailBody body, CancellationToken cancellationToken)
        {
            if (Interlocked.Exchange(ref FailNext, 0) == 1)
            {
                LastFailedBody = body.Text;
                // Deliberately holds the body, and so the link: logging the message would leak it.
                throw new IOException("disk full: " + body.Text);
            }
            Messages.Enqueue(new Sent(to, subject, body.Text));
            return Task.CompletedTask;
        }
    }

    // The app with a capturing sender, and people who browse it.
    private sealed class Harness : IDisposable
    {
        public RoomsFactory F { get; } = new();
        public CapturingSender Sender { get; } = new();
        public WarningLog Log { get; } = new();
        private readonly WebApplicationFactory<Program> _app;

        public Harness()
        {
            _app = F.WithWebHostBuilder(b =>
            {
                b.ConfigureServices(s => s.AddSingleton<IEmailSender>(Sender));
                b.ConfigureLogging(l => l.AddProvider(Log));
            });
        }

        public Person NewPerson() => new(_app.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri(RoomsFactory.BaseUrl),
            AllowAutoRedirect = false,
            HandleCookies = true,
        }));

        public Guid Member(string email = "owner@example.com", string language = "en")
        {
            var id = F.SeedOwner(email);
            AddMembership(F, id);
            F.WithDb(db =>
            {
                db.Users.Single(u => u.Id == id).UiLanguage = language;
                db.SaveChanges();
                return 0;
            });
            return id;
        }

        public Task<HttpResponseMessage> Ask(Person person, string email) => person.Post("/auth/request-link", new { email });

        // Waits until the dispatcher has handled everything asked so far (each
        // request is queued before it is answered). Returns what was sent.
        public async Task<List<Sent>> Settled()
        {
            var queue = _app.Services.GetRequiredService<EmailQueue>();
            for (var i = 0; i < 1000 && queue.Unfinished > 0; i++)
                await Task.Delay(10);
            Assert.Equal(0, queue.Unfinished);
            return Sender.Messages.ToList();
        }

        public void Dispose() { _app.Dispose(); F.Dispose(); }
    }

    private static void AddMembership(RoomsFactory f, Guid userId)
    {
        var projectId = f.SeedProject();
        f.WithDb(db =>
        {
            db.ProjectMembers.Add(new ProjectMember
            {
                Id = Guid.NewGuid(), ProjectId = projectId, UserId = userId, Role = MemberRole.Owner, JoinedAt = f.Now,
            });
            db.SaveChanges();
            return 0;
        });
    }

    private static async Task AssertEmptyAccepted(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal("", await response.Content.ReadAsStringAsync());
    }

    // ---- A member gets one email ----
    [Fact]
    public async Task A_member_gets_exactly_one_email_whose_link_signs_in_once()
    {
        using var h = new Harness();
        var id = h.Member("owner@example.com");
        var person = h.NewPerson();

        // Spaces and capitals do not matter.
        await AssertEmptyAccepted(await h.Ask(person, "  Owner@Example.COM "));

        var sent = Assert.Single(await h.Settled());
        Assert.Equal("owner@example.com", sent.To);
        Assert.Contains("sign-in link", sent.Subject);
        Assert.Contains("works once", sent.Body);
        Assert.Contains("30 minutes", sent.Body);
        Assert.Contains("you can ignore this email", sent.Body);
        var first = await person.Redeem(sent.Token);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(id, (await person.Json(first)).GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.BadRequest, (await h.NewPerson().Redeem(sent.Token)).StatusCode);
        await AssertInvalid(await RedeemCode(h.NewPerson(), sent, sent.Code));
    }

    [Fact]
    public async Task The_consultant_gets_an_email_without_any_membership()
    {
        using var h = new Harness();

        await AssertEmptyAccepted(await h.Ask(h.NewPerson(), RoomsFactory.ConsultantEmail));

        Assert.Equal(RoomsFactory.ConsultantEmail, Assert.Single(await h.Settled()).To);
    }

    [Fact]
    public async Task A_Turkish_user_gets_the_Turkish_text_and_an_English_one_gets_English()
    {
        using var h = new Harness();
        h.Member("ayse@example.com", "tr");
        h.Member("john@example.com", "en");

        await h.Ask(h.NewPerson(), "ayse@example.com");
        await h.Ask(h.NewPerson(), "john@example.com");

        var sent = await h.Settled();
        var tr = sent.Single(m => m.To == "ayse@example.com");
        Assert.Equal("Idea Discovery Rooms giriş bağlantınız", tr.Subject);
        Assert.Contains("yalnızca bir kez çalışır ve 30 dakika sonra", tr.Body);
        Assert.Contains("siz istemediyseniz", tr.Body);
        Assert.DoesNotContain("works once", tr.Body);
        var en = sent.Single(m => m.To == "john@example.com");
        Assert.Equal("Your sign-in link for Idea Discovery Rooms", en.Subject);
        Assert.DoesNotContain("bağlantı", en.Body);
    }

    // ---- The answer never says whether an email is known ----
    [Theory]
    [InlineData("unknown")]
    [InlineData("no-membership")]
    [InlineData("malformed")]
    [InlineData("empty-email")]
    [InlineData("json-without-email")]
    [InlineData("no-body")]
    [InlineData("text-body")]
    [InlineData("very-long")]
    public async Task Whatever_the_email_the_answer_is_the_same_empty_202_and_nothing_is_sent(string kind)
    {
        using var h = new Harness();
        h.F.SeedOwner("lonely@example.com"); // a user, but in no project
        var person = h.NewPerson();

        var response = kind switch
        {
            "unknown" => await h.Ask(person, "nobody@example.com"),
            "no-membership" => await h.Ask(person, "lonely@example.com"),
            "malformed" => await h.Ask(person, "not an email"),
            "empty-email" => await h.Ask(person, ""),
            "json-without-email" => await person.Post("/auth/request-link", new { other = 1 }),
            "no-body" => await person.Post("/auth/request-link"),
            "text-body" => await SendText(person),
            _ => await h.Ask(person, new string('a', 400) + "@example.com"),
        };

        await AssertEmptyAccepted(response);
        Assert.Empty(await h.Settled());
        Assert.Equal(0, h.F.WithDb(db => db.SignInTokens.Count()));
        Assert.Equal(0, h.F.WithDb(db => db.AuditEvents.Count(a => a.Action.StartsWith("sign_in_link"))));
    }

    [Fact]
    public async Task A_member_and_an_unknown_email_get_the_same_answer_down_to_the_headers()
    {
        using var h = new Harness();
        h.Member("owner@example.com");

        var known = await h.Ask(h.NewPerson(), "owner@example.com");
        var unknown = await h.Ask(h.NewPerson(), "nobody@example.com");

        await AssertEmptyAccepted(known);
        await AssertEmptyAccepted(unknown);
        Assert.Equal(known.Headers.Select(x => x.Key).Order(), unknown.Headers.Select(x => x.Key).Order());
        Assert.Equal(known.Content.Headers.Select(x => x.Key).Order(), unknown.Content.Headers.Select(x => x.Key).Order());
    }

    private static async Task<HttpResponseMessage> SendText(Person person)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/auth/request-link")
        {
            Content = new StringContent("not json at all", System.Text.Encoding.UTF8, "text/plain"),
        };
        request.Headers.TryAddWithoutValidation("Origin", RoomsFactory.BaseUrl);
        request.Headers.TryAddWithoutValidation("X-CSRF-TOKEN", await person.CsrfToken());
        return await person.Http.SendAsync(request);
    }

    // ---- Only the newest link works ----
    [Fact]
    public async Task A_second_request_ends_the_first_link_and_leaves_invitation_links_alone()
    {
        using var h = new Harness();
        h.Member();
        var invitation = h.F.SeedInvitation(h.F.SeedProject(), "someone-else@example.com");
        await h.F.InvitationToken(invitation);
        var person = h.NewPerson();

        await h.Ask(person, "owner@example.com");
        await h.Settled();
        await h.Ask(person, "owner@example.com");
        var sent = await h.Settled();

        Assert.Equal(2, sent.Count);
        Assert.NotEqual(sent[0].Code, sent[1].Code);
        await AssertInvalid(await RedeemCode(h.NewPerson(), sent[0], sent[0].Code));
        Assert.Equal(HttpStatusCode.BadRequest, (await h.NewPerson().Redeem(sent[0].Token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await h.NewPerson().Redeem(sent[1].Token)).StatusCode);
        Assert.Null(h.F.WithDb(db => db.SignInTokens.Single(t => t.InvitationId == invitation).RevokedAt));
    }

    private static Task<HttpResponseMessage> RedeemCode(Person person, Sent sent, string code) =>
        person.Post("/auth/redeem", new { email = sent.To, code });

    private static async Task AssertInvalid(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("""{"error":"link_not_valid"}""", await response.Content.ReadAsStringAsync());
    }

    private static async Task<Sent> Requested(Harness h)
    {
        h.Member();
        await AssertEmptyAccepted(await h.Ask(h.NewPerson(), "owner@example.com"));
        return Assert.Single(await h.Settled());
    }

    [Fact]
    public async Task A_code_creates_the_same_session_once_and_spends_the_link_too()
    {
        using var h = new Harness();
        var sent = await Requested(h);
        var row = h.F.WithDb(db => db.SignInTokens.Single());
        var hasher = h.F.Services.GetRequiredService<TokenHasher>();
        Assert.Equal(hasher.HashCodeFor(row.Id, sent.Code), row.CodeHash);
        Assert.NotEqual(hasher.HashCodeFor(Guid.NewGuid(), sent.Code), row.CodeHash);
        Assert.DoesNotContain(sent.Code, sent.Subject);
        h.F.Clock.Advance(TimeSpan.FromMinutes(10) - TimeSpan.FromSeconds(1));
        var person = h.NewPerson();
        for (var i = 0; i < 4; i++) await AssertInvalid(await RedeemCode(person, sent, sent.WrongCode));
        var response = await person.Post("/auth/redeem", new { email = "  Owner@Example.COM ", code = sent.Code });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(row.UserId, (await person.Json(response)).GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.OK, (await person.Me()).StatusCode);
        Assert.Equal(h.F.Now.AddDays(30), h.F.WithDb(db => db.UserSessions.Single().ExpiresAt));
        await AssertInvalid(await RedeemCode(h.NewPerson(), sent, sent.Code));
        await AssertInvalid(await h.NewPerson().Redeem(sent.Token));
        Assert.Single(h.F.WithDb(db => db.AuditEvents.Where(a => a.Action == "sign_in").ToList()));
    }

    // A new request revokes the older row, so this state should not arise. It must not break sign-in.
    [Fact]
    public async Task Two_live_codes_for_one_person_leave_the_newest_working()
    {
        using var h = new Harness();
        var sent = await Requested(h);
        var hasher = h.F.Services.GetRequiredService<TokenHasher>();
        h.F.WithDb(db =>
        {
            var older = new SignInToken
            {
                Id = Guid.NewGuid(), Purpose = TokenPurpose.SignIn, UserId = db.SignInTokens.Single().UserId,
                TokenHash = hasher.Hash("older"), CreatedAt = h.F.Now.AddMinutes(-1), ExpiresAt = h.F.Now.AddMinutes(29),
            };
            older.CodeHash = hasher.HashCodeFor(older.Id, sent.WrongCode);
            db.SignInTokens.Add(older);
            db.SaveChanges();
            return 0;
        });

        Assert.Equal(HttpStatusCode.OK, (await RedeemCode(h.NewPerson(), sent, sent.Code)).StatusCode);
    }

    [Fact]
    public async Task At_ten_minutes_the_code_expires_but_the_link_still_works()
    {
        using var h = new Harness();
        var sent = await Requested(h);
        h.F.Clock.Advance(TimeSpan.FromMinutes(10));
        await AssertInvalid(await RedeemCode(h.NewPerson(), sent, sent.Code));
        Assert.Equal(HttpStatusCode.OK, (await h.NewPerson().Redeem(sent.Token)).StatusCode);
    }

    [Fact]
    public async Task Five_wrong_codes_across_browsers_disable_only_the_code_even_in_parallel()
    {
        using var h = new Harness();
        var sent = await Requested(h);
        var people = Enumerable.Range(0, 7).Select(_ => h.NewPerson()).ToList();
        var responses = await Task.WhenAll(people.Select(p => Task.Run(() => RedeemCode(p, sent, sent.WrongCode))));
        foreach (var response in responses) await AssertInvalid(response);
        Assert.Equal(5, h.F.WithDb(db => db.SignInTokens.Single().FailedCodeAttempts));
        await AssertInvalid(await RedeemCode(h.NewPerson(), sent, sent.Code));
        Assert.Equal(0, h.F.WithDb(db => db.UserSessions.Count()));
        Assert.Equal(HttpStatusCode.OK, (await h.NewPerson().Redeem(sent.Token)).StatusCode);
    }

    // The newest email after asking once more. Its code is null when the email offers the link alone.
    private static async Task<(Sent Email, string? Code)> AskAgain(Harness h)
    {
        await AssertEmptyAccepted(await h.Ask(h.NewPerson(), "owner@example.com"));
        var email = (await h.Settled())[^1];
        var code = email.Body.Split('\n', StringSplitOptions.TrimEntries)
            .SingleOrDefault(l => l.Length == 6 && l.All(char.IsAsciiDigit));
        return (email, code);
    }

    // Each new request revokes the row before it, whose failures must still count.
    [Fact]
    public async Task Ten_wrong_codes_in_a_day_stop_the_codes_until_they_are_a_day_old()
    {
        using var h = new Harness();
        h.Member();
        async Task Guess(Sent email, int times)
        {
            for (var i = 0; i < times; i++) await AssertInvalid(await RedeemCode(h.NewPerson(), email, email.WrongCode));
        }

        await Guess((await AskAgain(h)).Email, 5);
        await Guess((await AskAgain(h)).Email, 4);
        var afterNine = await AskAgain(h);
        Assert.NotNull(afterNine.Code);
        await Guess(afterNine.Email, 1);

        h.F.Clock.Advance(TimeSpan.FromMinutes(61)); // past the hourly limit on requests
        var afterTen = await AskAgain(h);
        Assert.Null(afterTen.Code);
        Assert.Null(h.F.WithDb(db => db.SignInTokens.OrderByDescending(t => t.CreatedAt).First().CodeHash));

        h.F.Clock.Advance(TimeSpan.FromHours(24));
        Assert.NotNull((await AskAgain(h)).Code);
    }

    // The newest code has guesses of its own left; the person's day does not.
    [Fact]
    public async Task At_ten_wrong_codes_in_a_day_an_unused_code_is_refused_even_in_parallel()
    {
        using var h = new Harness();
        var sent = await Requested(h);
        var hasher = h.F.Services.GetRequiredService<TokenHasher>();
        h.F.WithDb(db =>
        {
            db.SignInTokens.Add(new SignInToken
            {
                Id = Guid.NewGuid(), Purpose = TokenPurpose.SignIn, UserId = db.SignInTokens.Single().UserId,
                TokenHash = hasher.Hash("older"), CreatedAt = h.F.Now.AddHours(-23),
                ExpiresAt = h.F.Now.AddHours(-22), RevokedAt = h.F.Now.AddHours(-22), FailedCodeAttempts = 9,
            });
            db.SaveChanges();
            return 0;
        });

        var people = Enumerable.Range(0, 6).Select(_ => h.NewPerson()).ToList();
        foreach (var response in await Task.WhenAll(people.Select(p => Task.Run(() => RedeemCode(p, sent, sent.WrongCode)))))
            await AssertInvalid(response);

        Assert.Equal(10, h.F.WithDb(db => db.SignInTokens.Sum(t => t.FailedCodeAttempts)));
        await AssertInvalid(await RedeemCode(h.NewPerson(), sent, sent.Code));
        Assert.Equal(7, h.F.WithDb(db => db.AuditEvents.Count(a => a.Action == "sign_in_failed")));
        Assert.Equal(HttpStatusCode.OK, (await h.NewPerson().Redeem(sent.Token)).StatusCode);
    }

    // One commit for the count and the audit entry: if one cannot be written, neither is.
    [Fact]
    public async Task A_wrong_code_saves_its_count_and_its_audit_entry_together()
    {
        using var h = new Harness();
        var sent = await Requested(h);
        h.F.WithDb(db => db.Database.ExecuteSqlRaw(
            "CREATE TRIGGER no_audit BEFORE INSERT ON AuditEvents BEGIN SELECT RAISE(ABORT, 'no'); END"));

        await Record.ExceptionAsync(() => RedeemCode(h.NewPerson(), sent, sent.WrongCode));

        Assert.Equal(0, h.F.WithDb(db => db.SignInTokens.Single().FailedCodeAttempts));
    }

    [Fact]
    public async Task The_link_only_email_still_signs_in()
    {
        using var h = new Harness();
        await Requested(h);
        h.F.WithDb(db => db.SignInTokens.ExecuteUpdate(s => s.SetProperty(t => t.FailedCodeAttempts, 10)));

        var (email, code) = await AskAgain(h);

        Assert.Null(code);
        Assert.DoesNotContain("code", email.Body);
        Assert.Equal(HttpStatusCode.OK, (await h.NewPerson().Redeem(email.Token)).StatusCode);
    }

    [Fact]
    public async Task Parallel_use_of_a_link_and_its_code_creates_exactly_one_session()
    {
        using var h = new Harness();
        var sent = await Requested(h);
        var people = Enumerable.Range(0, 6).Select(_ => h.NewPerson()).ToList();
        var responses = await Task.WhenAll(people.Select((p, i) => Task.Run(() =>
            i % 2 == 0 ? p.Redeem(sent.Token) : RedeemCode(p, sent, sent.Code))));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        foreach (var response in responses.Where(r => r.StatusCode != HttpStatusCode.OK)) await AssertInvalid(response);
        Assert.Equal(1, h.F.WithDb(db => db.UserSessions.Count()));
    }

    [Fact]
    public async Task A_code_requires_its_address_exactly_six_digits_and_the_usual_request_protections()
    {
        using var h = new Harness();
        var sent = await Requested(h);
        var person = h.NewPerson();
        var email = sent.To;
        var valid = new { email, code = sent.Code };
        Assert.Equal(HttpStatusCode.Forbidden, (await person.Post("/auth/redeem", valid, csrf: false)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await person.Post("/auth/redeem", valid, origin: "https://evil.test")).StatusCode);
        await AssertInvalid(await person.Post("/auth/redeem", new { email = "nobody@example.com", code = sent.Code }));
        await AssertInvalid(await person.Post("/auth/redeem", new { email, code = "１２３４５６" }));
        await AssertInvalid(await person.Post("/auth/redeem", new { email, code = "12345" }));
        await AssertInvalid(await person.Post("/auth/redeem", new { email, code = 123456 }));
        await AssertInvalid(await person.Post("/auth/redeem", new { email, code = sent.Code, token = sent.Token }));
        Assert.Equal(0, h.F.WithDb(db => db.SignInTokens.Single().FailedCodeAttempts));
        Assert.Equal(HttpStatusCode.OK, (await person.Post("/auth/redeem", valid)).StatusCode);
    }

    [Fact]
    public async Task Codes_and_links_share_the_same_IP_limit()
    {
        using var h = new Harness();
        var sent = await Requested(h);
        var person = h.NewPerson();
        for (var i = 0; i < 10; i++) await AssertInvalid(await person.Redeem("guess"));
        Assert.Equal(HttpStatusCode.TooManyRequests, (await RedeemCode(person, sent, sent.Code)).StatusCode);
        Assert.Null(h.F.WithDb(db => db.SignInTokens.Single().UsedAt));
    }

    [Theory]
    [InlineData("")]
    [InlineData("/discussion")]
    [InlineData("/discussion?c=23")]
    [InlineData("/summary")]
    public async Task A_member_can_return_to_a_room_from_the_email_fragment(string suffix)
    {
        using var h = new Harness();
        h.Member();
        var id = h.F.WithDb(db => db.ProjectMembers.Single().ProjectId);
        var destination = $"/projects/{id}{suffix}";
        await AssertEmptyAccepted(await h.NewPerson().Post("/auth/request-link", new { email = "owner@example.com", destination }));
        var sent = Assert.Single(await h.Settled());
        Assert.Equal($"{RoomsFactory.BaseUrl}/sign-in#t={sent.Token}&next={Uri.EscapeDataString(destination)}", sent.Link);
        Assert.Equal(HttpStatusCode.OK, (await h.NewPerson().Redeem(sent.Token)).StatusCode);
    }

    [Fact]
    public async Task An_untrusted_or_non_member_destination_is_dropped_before_sending()
    {
        using var h = new Harness();
        h.Member();
        var project = h.F.WithDb(db => db.ProjectMembers.Single().ProjectId);
        foreach (var destination in new[] { $"/projects/{h.F.SeedProject()}", "https://evil.test", $"/projects/{project}/summary?c=1" })
            await AssertEmptyAccepted(await h.NewPerson().Post("/auth/request-link", new { email = "owner@example.com", destination }));
        var sent = await h.Settled();
        Assert.Equal(3, sent.Count);
        Assert.All(sent, m => Assert.Equal($"{RoomsFactory.BaseUrl}/sign-in#t={m.Token}", m.Link));
    }

    [Theory]
    [InlineData("/discussion?c=0")]
    [InlineData("/discussion?c=-1")]
    [InlineData("/discussion?c=1&next=evil")]
    [InlineData("/discussion?c=2147483648")]
    [InlineData("/discussion#token")]
    [InlineData("/discussion%3Fc=1")]
    [InlineData("/../consultant")]
    [InlineData("/summary\n")]
    public void Only_exact_room_routes_can_be_queued(string suffix) =>
        Assert.Null(SignInDestination.Parse($"/projects/{Guid.NewGuid()}{suffix}"));

    // ---- Limits ----
    [Fact]
    public async Task The_fourth_request_in_an_hour_sends_nothing_and_still_answers_202_and_an_hour_later_sending_works_again()
    {
        using var h = new Harness();
        var id = h.Member();
        var person = h.NewPerson();

        for (var i = 0; i < 3; i++) await AssertEmptyAccepted(await h.Ask(person, "owner@example.com"));
        await AssertEmptyAccepted(await h.Ask(person, "owner@example.com"));

        Assert.Equal(3, (await h.Settled()).Count);
        Assert.Equal(3, h.F.WithDb(db => db.AuditEvents.Count(a => a.Action == "sign_in_link_requested" && a.ActorUserId == id)));
        Assert.Equal(1, h.F.WithDb(db => db.AuditEvents.Count(a => a.Action == "sign_in_link_limited" && a.ActorUserId == id)));
        Assert.Equal(3, h.F.WithDb(db => db.SignInTokens.Count(t => t.UserId == id)));

        h.F.Clock.Advance(TimeSpan.FromMinutes(61));
        await AssertEmptyAccepted(await h.Ask(person, "owner@example.com"));
        Assert.Equal(4, (await h.Settled()).Count);
    }

    [Fact]
    public async Task Links_the_consultant_copied_do_not_count_toward_the_limit()
    {
        using var h = new Harness();
        var id = h.Member();
        var burak = h.NewPerson();
        Assert.Equal(HttpStatusCode.OK, (await burak.Redeem(await h.F.UserToken(h.F.ConsultantId()))).StatusCode);
        for (var i = 0; i < 4; i++)
            Assert.Equal(HttpStatusCode.OK, (await burak.Post($"/consultant/users/{id}/sign-in-link")).StatusCode);
        Assert.Equal(4, h.F.WithDb(db => db.AuditEvents.Count(a => a.Action == "sign_in_link_copied")));

        await h.Ask(h.NewPerson(), "owner@example.com");

        Assert.Single(await h.Settled());
    }

    [Fact]
    public async Task One_address_may_ask_ten_times_an_hour_and_then_gets_429_with_nothing_sent()
    {
        using var h = new Harness();
        h.Member();
        var person = h.NewPerson();

        for (var i = 0; i < 10; i++) await AssertEmptyAccepted(await h.Ask(person, $"nobody{i}@example.com"));
        var limited = await h.Ask(person, "owner@example.com");

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Empty(await h.Settled());
    }

    // ---- What is written down ----
    [Fact]
    public async Task The_audit_rows_name_the_person_and_hold_no_token_or_link()
    {
        using var h = new Harness();
        var id = h.Member();
        var person = h.NewPerson();
        for (var i = 0; i < 4; i++) await h.Ask(person, "owner@example.com");
        await h.Ask(person, "nobody@example.com");
        var sent = await h.Settled();

        var audit = h.F.WithDb(db => db.AuditEvents.ToList());
        Assert.Equal(3, audit.Count(a => a.Action == "sign_in_link_requested" && a.ActorUserId == id));
        Assert.Single(audit, a => a.Action == "sign_in_link_limited" && a.ActorUserId == id);
        Assert.DoesNotContain(audit, a => a.Action.StartsWith("sign_in_link") && a.Details is not null);
        var everything = JsonSerializer.Serialize(audit);
        Assert.Equal(3, sent.Count);
        foreach (var message in sent)
            Assert.DoesNotContain(message.Token, everything);
        Assert.DoesNotContain("/sign-in", everything);
    }

    // ---- The usual request checks apply ----
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_request_without_the_CSRF_proof_or_from_another_origin_is_refused_and_sends_nothing(bool wrongOrigin)
    {
        using var h = new Harness();
        h.Member();

        var response = await h.NewPerson().Post("/auth/request-link", new { email = "owner@example.com" },
            origin: wrongOrigin ? "https://evil.test" : RoomsFactory.BaseUrl, csrf: wrongOrigin);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(await h.Settled());
        Assert.Equal(0, h.F.WithDb(db => db.SignInTokens.Count()));
    }

    [Fact]
    public async Task Parallel_requests_for_one_email_still_send_exactly_three()
    {
        using var h = new Harness();
        h.Member();
        var people = Enumerable.Range(0, 8).Select(_ => h.NewPerson()).ToList();

        var answers = await Task.WhenAll(people.Select(p => h.Ask(p, "owner@example.com")));

        foreach (var answer in answers) await AssertEmptyAccepted(answer);
        Assert.Equal(3, (await h.Settled()).Count);
        Assert.Equal(3, h.F.WithDb(db => db.AuditEvents.Count(a => a.Action == "sign_in_link_requested")));
        Assert.Equal(5, h.F.WithDb(db => db.AuditEvents.Count(a => a.Action == "sign_in_link_limited")));
    }

    // ---- Sending ----
    [Fact]
    public async Task A_send_failure_is_survived_and_the_next_email_still_goes_out()
    {
        using var h = new Harness();
        h.Member("a@example.com");
        h.Member("b@example.com");
        h.Sender.FailNext = 1;

        await h.Ask(h.NewPerson(), "a@example.com");
        await h.Ask(h.NewPerson(), "b@example.com");

        Assert.Equal("b@example.com", Assert.Single(await h.Settled()).To);
    }

    [Fact]
    public async Task A_failed_send_logs_a_warning_that_holds_no_link_token_or_address()
    {
        using var h = new Harness();
        h.Member("a@example.com");
        h.Sender.FailNext = 1;

        await h.Ask(h.NewPerson(), "a@example.com");
        await h.Settled();

        Assert.Contains(h.Log.Lines, l => l.Contains("could not be sent"));
        var failed = Assert.IsType<string>(h.Sender.LastFailedBody);
        var token = new Sent("a@example.com", "", failed).Token;
        var code = new Sent("a@example.com", "", failed).Code;
        Assert.DoesNotContain(h.Log.Lines, line => line.Contains(code));
        AssertNothingSecretLogged(h, token, "a@example.com");
    }

    [Fact]
    public async Task A_failed_database_step_logs_a_warning_without_secrets_and_the_dispatcher_carries_on()
    {
        using var h = new Harness();
        h.Member("a@example.com");
        h.F.WithDb(db => db.Database.ExecuteSqlRaw("ALTER TABLE SignInTokens RENAME TO SignInTokensGone"));

        await h.Ask(h.NewPerson(), "a@example.com");
        await h.Settled();

        Assert.Contains(h.Log.Lines, l => l.Contains("could not be handled"));
        Assert.Empty(h.Sender.Messages);
        AssertNothingSecretLogged(h, null, "a@example.com");

        h.F.WithDb(db => db.Database.ExecuteSqlRaw("ALTER TABLE SignInTokensGone RENAME TO SignInTokens"));
        h.Member("b@example.com");
        await h.Ask(h.NewPerson(), "b@example.com");
        Assert.Equal("b@example.com", Assert.Single(await h.Settled()).To);
    }

    private static void AssertNothingSecretLogged(Harness h, string? token, string email)
    {
        Assert.DoesNotContain(h.Log.Lines, l => l.Contains("#t=") || l.Contains("/sign-in") || l.Contains(email));
        if (token is not null) Assert.DoesNotContain(h.Log.Lines, l => l.Contains(token));
    }

    [Fact]
    public async Task In_Development_the_Folder_sender_writes_the_email_to_a_file()
    {
        var folder = Path.Combine(Path.GetTempPath(), "idr-emails-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var f = new RoomsFactory();
            AddMembership(f, f.SeedOwner("owner@example.com"));
            using var app = f.WithWebHostBuilder(b => b.UseSetting("Email:FolderPath", folder));
            var person = new Person(app.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri(RoomsFactory.BaseUrl),
                HandleCookies = true,
            }));

            await AssertEmptyAccepted(await person.Post("/auth/request-link", new { email = "owner@example.com" }));
            // The file may be half-written until the queue has finished with the email.
            var queue = app.Services.GetRequiredService<EmailQueue>();
            for (var i = 0; i < 1000 && queue.Unfinished > 0; i++) await Task.Delay(10);
            Assert.Equal(0, queue.Unfinished);

            var file = Assert.Single(Directory.GetFiles(folder, "*.eml"));
            var text = await File.ReadAllTextAsync(file);
            Assert.Contains("To: owner@example.com", text);
            Assert.Contains("From: Idea Discovery Rooms <no-reply@example.test>", text);
            Assert.Contains(RoomsFactory.BaseUrl + "/sign-in#t=", text);
            Assert.Contains("multipart/alternative", text);
            Assert.Contains("text/html", text);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    // ---- Startup ----
    private sealed class WarningLog : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Lines { get; } = new();
        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            // The exception is part of the line, so a logged exception cannot hide a leak.
            if (logLevel >= LogLevel.Warning) Lines.Enqueue(formatter(state, exception) + exception);
        }
        public void Dispose() { }
    }

    private sealed class ProductionFactory : WebApplicationFactory<Program>
    {
        private readonly SqliteConnection _keepAlive;
        private readonly Dictionary<string, string?> _settings;
        public WarningLog Log { get; } = new();

        public ProductionFactory(Dictionary<string, string?>? extra = null)
        {
            var connection = $"Data Source=file:{Guid.NewGuid():N}?mode=memory&cache=shared";
            _keepAlive = new SqliteConnection(connection);
            _keepAlive.Open();
            _settings = ProductionSettings.Good(connection);
            foreach (var (k, v) in extra ?? []) _settings[k] = v;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            foreach (var (k, v) in _settings)
                if (v is not null) builder.UseSetting(k, v);
            builder.ConfigureLogging(l => l.AddProvider(Log));
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (!disposing) return;
            _keepAlive.Dispose();
            ProductionSettings.DeleteKeys(_settings);
        }
    }

    [Theory]
    [InlineData("Folder")]
    [InlineData("folder")]
    [InlineData("Carrier-pigeon")]
    public void Outside_Development_the_Folder_sender_and_unknown_providers_stop_the_app_from_starting(string provider)
    {
        using var f = new ProductionFactory(new() { ["Email:Provider"] = provider });

        var error = Assert.ThrowsAny<Exception>(() => f.CreateClient());

        var messages = new List<string>();
        for (var e = error; e is not null; e = e.InnerException) messages.Add(e.Message);
        Assert.Contains(messages, m => m.Contains("Email:Provider"));
    }

    [Fact]
    public void Outside_Development_with_no_provider_the_app_refuses_to_start()
    {
        using var f = new ProductionFactory(new() { ["Email:Provider"] = null });

        var error = Assert.ThrowsAny<Exception>(() => f.CreateClient());

        var messages = new List<string>();
        for (var e = error; e is not null; e = e.InnerException) messages.Add(e.Message);
        Assert.Contains(messages, m => m.Contains("Email:Provider is not set"));
    }

    [Fact]
    public async Task In_Development_with_no_provider_the_app_starts_with_a_warning_and_drops_the_email_without_the_link()
    {
        using var f = new RoomsFactory();
        AddMembership(f, f.SeedOwner("owner@example.com"));
        var log = new WarningLog();
        using var app = f.WithWebHostBuilder(b =>
        {
            b.UseSetting("Email:Provider", "");
            b.ConfigureLogging(l => l.AddProvider(log));
        });
        var person = new Person(app.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri(RoomsFactory.BaseUrl),
            HandleCookies = true,
        }));

        Assert.Contains(log.Lines, l => l.Contains("Email:Provider is not set"));
        await AssertEmptyAccepted(await person.Post("/auth/request-link", new { email = "owner@example.com" }));
        for (var i = 0; i < 500 && !log.Lines.Any(l => l.Contains("an email was dropped")); i++)
            await Task.Delay(10);

        Assert.Contains(log.Lines, l => l.Contains("an email was dropped"));
        Assert.DoesNotContain(log.Lines, l => l.Contains("/sign-in") || l.Contains("#t="));
    }
}

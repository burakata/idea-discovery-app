using System.Collections.Concurrent;
using System.Net;
using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Mail;
using IdeaDiscovery.Api.Notifications;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace IdeaDiscovery.Api.Tests;

// "Something is waiting for you" emails (R21): who gets one, when, and that none is ever repeated.
public sealed class ActionEmailTests : IDisposable
{
    private const string Secret = "SECRET-WORDS-NEVER-EMAILED";

    private sealed class CapturingSender : IEmailSender
    {
        public ConcurrentQueue<SentMail> Messages { get; } = new();
        public int FailNext;
        public Exception Failure = new EmailDeliveryException("timeout", 3);

        public Task SendAsync(string to, string subject, EmailBody body, CancellationToken cancellationToken)
        {
            if (Interlocked.Decrement(ref FailNext) >= 0) throw Failure;
            Messages.Enqueue(new SentMail(to, subject, body.Text, body.Html));
            return Task.CompletedTask;
        }
    }

    private readonly RoomsFactory _f = new();
    private readonly CapturingSender _sender = new();
    private readonly WebApplicationFactory<Program> _app;
    private readonly Guid _project;
    private readonly Guid _conversation;
    private readonly Guid _burak;
    private readonly Guid _ayse;
    private readonly Guid _mehmet;

    public ActionEmailTests()
    {
        _app = _f.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<IEmailSender>(_sender)));
        _project = _f.SeedProject("Corner Shop");
        _burak = _f.ConsultantId();
        _ayse = _f.SeedOwner("ayse@example.com", "Ayse Yilmaz");
        _mehmet = _f.SeedOwner("mehmet@example.com", "Mehmet Kaya");
        _conversation = Guid.NewGuid();
        _f.WithDb(db =>
        {
            db.Conversations.Add(new Conversation
            {
                Id = _conversation, ProjectId = _project, Number = 1, State = ConversationState.Active,
                StartedAt = _f.Now, StartedById = _burak,
            });
            db.SaveChanges();
            return 0;
        });
        Join(_project, _burak, MemberRole.Consultant);
        Join(_project, _ayse, MemberRole.Owner);
        Join(_project, _mehmet, MemberRole.Owner);
        // Everything below happens after the members joined.
        Later(TimeSpan.FromMinutes(1));
    }

    public void Dispose() { _app.Dispose(); _f.Dispose(); }

    // ---- Burak ----

    [Fact]
    public async Task A_draft_ready_for_Burak_sends_him_one_email_and_no_second_until_he_opens_the_project()
    {
        SeedDraft(LeadDraftState.Ready);

        var first = await Pass();
        var mail = Assert.Single(first);
        Assert.Equal("consultant@rooms.test", mail.To);
        Assert.Contains("Corner Shop", mail.Subject);
        AssertDestination(mail, "");

        // More arrives, and the worker runs again and again: still the one email.
        Later(TimeSpan.FromMinutes(10));
        SeedProposal();
        Assert.Single(await Pass());
        Later(TimeSpan.FromHours(30));
        Assert.Single(await Pass());

        // He opens the project; the next thing that starts waiting is mailed again.
        var burak = await SignIn(_burak);
        Assert.Equal(HttpStatusCode.NoContent, (await burak.Post($"/projects/{_project}/opened")).StatusCode);
        Later(TimeSpan.FromMinutes(10));
        SeedJoinRequest();
        Assert.Equal(2, (await Pass()).Count);
    }

    [Fact]
    public async Task Something_that_waited_before_he_opened_the_project_does_not_send_another_email()
    {
        SeedDraft(LeadDraftState.Ready);
        var burak = await SignIn(_burak);
        Later(TimeSpan.FromMinutes(1));
        await burak.Post($"/projects/{_project}/opened");
        Later(TimeSpan.FromMinutes(10));

        Assert.Empty(await Pass());
    }

    [Fact]
    public async Task A_suggestion_ready_for_Burak_sends_one_email()
    {
        SeedProposal();
        Assert.Single(await Pass());
    }

    [Fact]
    public async Task A_join_request_waiting_for_Burak_sends_one_email()
    {
        SeedJoinRequest();
        Assert.Single(await Pass());
    }

    [Theory]
    [InlineData(LeadDraftState.Approved)]
    [InlineData(LeadDraftState.Rejected)]
    [InlineData(LeadDraftState.Published)]
    public async Task A_draft_that_is_not_ready_sends_nothing(LeadDraftState state)
    {
        SeedDraft(state);
        Assert.Empty(await Pass());
    }

    [Fact]
    public async Task Another_projects_waiting_items_do_not_count_for_this_one()
    {
        var other = _f.SeedProject("Other project");
        Join(other, _burak, MemberRole.Consultant);
        Later(TimeSpan.FromMinutes(1));
        _f.WithDb(db =>
        {
            db.JoinRequests.Add(new JoinRequest
            {
                Id = Guid.NewGuid(), ProjectId = other, Name = "Someone", SecretHash = "x", CreatedAt = _f.Now,
                ExpiresAt = _f.Now.AddDays(1), State = JoinRequestState.Pending,
            });
            db.SaveChanges();
            return 0;
        });

        var mail = Assert.Single(await Pass());
        Assert.Contains("Other project", mail.Subject);
        Assert.DoesNotContain("Corner Shop", mail.Body);
    }

    // ---- Owners ----

    [Fact]
    public async Task A_message_from_Burak_emails_each_owner_once_in_their_language_until_they_open_the_project()
    {
        _f.WithDb(db => { db.Users.Single(u => u.Id == _mehmet).UiLanguage = "tr"; db.SaveChanges(); return 0; });
        PostMessage(_burak, MessageAuthorKind.Person);

        var mails = await Pass();
        Assert.Equal(2, mails.Count);
        var english = Assert.Single(mails, m => m.To == "ayse@example.com");
        var turkish = Assert.Single(mails, m => m.To == "mehmet@example.com");
        Assert.Equal("Your answer is needed in \"Corner Shop\"", english.Subject);
        Assert.Equal("\"Corner Shop\" projesinde yanıtınız bekleniyor", turkish.Subject);
        Assert.All(mails, mail => AssertDestination(mail, "/discussion"));
        Assert.Contains("Open discussion", english.Body);
        Assert.Contains("Sohbeti aç", WebUtility.HtmlDecode(turkish.Html));

        Later(TimeSpan.FromDays(3));
        PostMessage(_burak, MessageAuthorKind.Person);
        Assert.Equal(2, (await Pass()).Count);
    }

    [Fact]
    public async Task A_message_from_the_AI_assistant_emails_the_owners()
    {
        PostMessage(null, MessageAuthorKind.Assistant);
        Assert.Equal(2, (await Pass()).Count);
    }

    [Fact]
    public async Task An_owner_gets_at_most_one_email_a_day_for_a_project_even_after_opening_it()
    {
        PostMessage(_burak, MessageAuthorKind.Person);
        Assert.Equal(2, (await Pass()).Count);

        Later(TimeSpan.FromHours(1));
        var ayse = await SignIn(_ayse);
        await ayse.Post($"/projects/{_project}/opened");
        Later(TimeSpan.FromMinutes(1));
        PostMessage(_burak, MessageAuthorKind.Person);

        // Ayse opened the project, but it is not yet a day since her last email.
        Assert.Equal(2, (await Pass()).Count);
        Later(TimeSpan.FromHours(24));
        var after = await Pass();
        Assert.Equal(3, after.Count);
        Assert.Equal("ayse@example.com", after[^1].To);
    }

    [Fact]
    public async Task Owners_writing_to_each_other_send_nothing()
    {
        PostMessage(_ayse, MessageAuthorKind.Person);
        Assert.Empty(await Pass());
    }

    [Fact]
    public async Task Burak_writing_in_a_finished_conversation_sends_nothing()
    {
        _f.WithDb(db => { db.Conversations.Single(c => c.Id == _conversation).State = ConversationState.Finished; db.SaveChanges(); return 0; });
        PostMessage(_burak, MessageAuthorKind.Person);
        Assert.Empty(await Pass());
    }

    [Fact]
    public async Task An_early_interpretation_the_owner_has_not_reacted_to_sends_an_email_but_not_after_they_reacted()
    {
        var statement = SeedStatement(SummaryGroup.Early);
        React(_ayse, statement, version: 1);

        var mails = await Pass();
        Assert.Equal("mehmet@example.com", Assert.Single(mails).To);
        AssertDestination(mails[0], "/summary");
        Assert.Contains("Review summary", mails[0].Html);

        // Reworded: Ayse's answer was for the earlier wording, so it counts again (a day later).
        Later(TimeSpan.FromDays(2));
        _f.WithDb(db =>
        {
            var s = db.SummaryStatements.Single(x => x.Id == statement);
            s.Version = 2; s.UpdatedAt = _f.Now; db.SaveChanges();
            return 0;
        });
        var after = await Pass();
        Assert.Contains(after, m => m.To == "ayse@example.com");
    }

    [Theory]
    [InlineData(SummaryGroup.Open)]
    [InlineData(SummaryGroup.Confirmed)]
    public async Task A_statement_that_is_not_an_early_interpretation_sends_nothing(SummaryGroup group)
    {
        SeedStatement(group);
        Assert.Empty(await Pass());
    }

    [Fact]
    public async Task A_removed_early_interpretation_sends_nothing()
    {
        var statement = SeedStatement(SummaryGroup.Early);
        _f.WithDb(db => { db.SummaryStatements.Single(s => s.Id == statement).RemovedAt = _f.Now; db.SaveChanges(); return 0; });
        Assert.Empty(await Pass());
    }

    // ---- Who is skipped ----

    [Fact]
    public async Task Turning_the_switch_off_sends_nothing_and_turning_it_on_again_sends_what_waits()
    {
        var ayse = await SignIn(_ayse);
        var off = await ayse.Put("/me/notifications", new { enabled = false });
        Assert.Equal(HttpStatusCode.OK, off.StatusCode);
        Assert.False((await ayse.Json(await ayse.Http.GetAsync("/me/notifications"))).GetProperty("enabled").GetBoolean());
        Assert.False((await ayse.Json(await ayse.Me())).GetProperty("emailNotifications").GetBoolean());

        PostMessage(_burak, MessageAuthorKind.Person);
        Assert.Equal("mehmet@example.com", Assert.Single(await Pass()).To);

        await ayse.Put("/me/notifications", new { enabled = true });
        Assert.Contains(await Pass(), m => m.To == "ayse@example.com");
    }

    [Fact]
    public async Task The_switch_is_on_by_default_and_refuses_a_bad_body_and_a_signed_out_caller()
    {
        var ayse = await SignIn(_ayse);
        Assert.True((await ayse.Json(await ayse.Http.GetAsync("/me/notifications"))).GetProperty("enabled").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest, (await ayse.Put("/me/notifications", new { enabled = "maybe" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ayse.Put("/me/notifications", new { })).StatusCode);

        var stranger = _f.NewPerson();
        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.Http.GetAsync("/me/notifications")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.Put("/me/notifications", new { enabled = false })).StatusCode);
    }

    [Fact]
    public async Task Someone_with_no_email_address_gets_nothing()
    {
        _f.WithDb(db => { db.Users.Single(u => u.Id == _ayse).Email = null; db.SaveChanges(); return 0; });
        PostMessage(_burak, MessageAuthorKind.Person);
        Assert.Equal("mehmet@example.com", Assert.Single(await Pass()).To);
    }

    [Fact]
    public async Task A_removed_member_gets_nothing()
    {
        _f.WithDb(db => { db.ProjectMembers.Remove(db.ProjectMembers.Single(m => m.UserId == _ayse)); db.SaveChanges(); return 0; });
        PostMessage(_burak, MessageAuthorKind.Person);
        Assert.Equal("mehmet@example.com", Assert.Single(await Pass()).To);
    }

    [Fact]
    public async Task A_non_member_opening_a_project_is_refused_and_changes_nothing_for_anyone()
    {
        var outsider = _f.SeedOwner("outsider@example.com", "Outsider");
        var person = await SignIn(outsider);
        Assert.Equal(HttpStatusCode.NotFound, (await person.Post($"/projects/{_project}/opened")).StatusCode);

        PostMessage(_burak, MessageAuthorKind.Person);
        Assert.DoesNotContain(await Pass(), m => m.To == "outsider@example.com");
        Assert.Equal(0, _f.WithDb(db => db.ProjectMembers.Count(m => m.UserId == outsider)));
    }

    [Fact]
    public async Task Opening_one_project_does_not_re_arm_another()
    {
        var other = _f.SeedProject("Other project");
        Join(other, _ayse, MemberRole.Owner);
        PostMessage(_burak, MessageAuthorKind.Person);
        await Pass();

        Later(TimeSpan.FromMinutes(1));
        var ayse = await SignIn(_ayse);
        await ayse.Post($"/projects/{other}/opened");
        Assert.True(_f.WithDb(db => db.ProjectMembers.Single(m => m.UserId == _ayse && m.ProjectId == _project).LastOpenedAt is null));
    }

    [Fact]
    public async Task Reading_the_project_with_a_GET_is_not_opening_it()
    {
        SeedDraft(LeadDraftState.Ready);
        await Pass();
        var burak = await SignIn(_burak);
        Later(TimeSpan.FromMinutes(1));
        await burak.Http.GetAsync($"/projects/{_project}");
        Assert.True(_f.WithDb(db => db.ProjectMembers.Single(m => m.UserId == _burak).LastOpenedAt is null));
    }

    // ---- What the email holds ----

    [Fact]
    public async Task The_emails_hold_the_projects_address_only_and_nothing_anyone_wrote()
    {
        SeedDraft(LeadDraftState.Ready, Secret);
        PostMessage(_burak, MessageAuthorKind.Person, Secret);
        SeedStatement(SummaryGroup.Early, Secret);

        var mails = await Pass();
        Assert.Equal(3, mails.Count);
        foreach (var mail in mails)
        {
            Assert.Contains($"{RoomsFactory.BaseUrl}/projects/{_project}", mail.Body);
            Assert.DoesNotContain("sign-in#", mail.Body);
            Assert.DoesNotContain("#t=", mail.Body);
            Assert.Empty(mail.Links);
            AssertDestination(mail, mail.To == "consultant@rooms.test" ? "" : "/discussion");
            foreach (var text in new[] { mail.Subject, mail.Body, mail.Html })
            {
                Assert.DoesNotContain(Secret, text);
                Assert.DoesNotContain("sign-in#", text);
                Assert.DoesNotContain("#t=", text);
            }
        }
        // Nobody else's name: Burak's email names neither owner, and each owner's names only themselves.
        Assert.DoesNotContain(mails, m => m.Body.Contains("Mehmet") && m.To != "mehmet@example.com");
        Assert.DoesNotContain(mails, m => m.Body.Contains("Ayse") && m.To != "ayse@example.com");
    }

    // ---- Never repeated ----

    [Fact]
    public async Task A_new_worker_after_a_restart_does_not_send_again()
    {
        SeedDraft(LeadDraftState.Ready);
        PostMessage(_burak, MessageAuthorKind.Person);
        Assert.Equal(3, (await Pass()).Count);

        var restarted = ActivatorUtilities.CreateInstance<NotificationWorker>(_app.Services);
        Assert.Equal(0, await restarted.RunOnceAsync(CancellationToken.None));
        Assert.Equal(3, (await Settled()).Count);
    }

    [Fact]
    public async Task Two_jobs_for_the_same_waiting_period_send_one_email()
    {
        PostMessage(_burak, MessageAuthorKind.Person);
        var queue = _app.Services.GetRequiredService<EmailQueue>();
        for (var i = 0; i < 4; i++) Assert.True(queue.Enqueue(new NotificationEmail(_ayse, _project)));

        Assert.Single(await Settled(), m => m.To == "ayse@example.com");
    }

    [Fact]
    public async Task Overlapping_worker_passes_send_one_email_per_person()
    {
        SeedDraft(LeadDraftState.Ready);
        PostMessage(_burak, MessageAuthorKind.Person);
        var worker = _app.Services.GetRequiredService<NotificationWorker>();
        await Task.WhenAll(worker.RunOnceAsync(default), worker.RunOnceAsync(default), worker.RunOnceAsync(default));

        Assert.Equal(3, (await Settled()).Count);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(429)]
    [InlineData(503)]
    public async Task A_send_that_failed_for_a_passing_reason_is_tried_again_on_the_next_pass_and_then_sent_once(int? status)
    {
        SeedDraft(LeadDraftState.Ready);
        _sender.Failure = new EmailDeliveryException("failed", 3, status);
        _sender.FailNext = 1;
        Assert.Empty(await Pass());
        Assert.Single(await Pass());
        Assert.Single(await Pass());
    }

    [Theory]
    [InlineData(401)]
    [InlineData(422)]
    public async Task A_send_that_was_refused_is_not_tried_again_until_the_person_opens_the_project(int status)
    {
        SeedDraft(LeadDraftState.Ready);
        _sender.Failure = new EmailDeliveryException("refused", 1, status);
        _sender.FailNext = 1;
        Assert.Empty(await Pass());
        Assert.Empty(await Pass());
        Later(TimeSpan.FromHours(1));
        Assert.Empty(await Pass());

        var burak = await SignIn(_burak);
        await burak.Post($"/projects/{_project}/opened");
        Later(TimeSpan.FromMinutes(10));
        SeedProposal();
        Assert.Single(await Pass());
    }

    // ---- In the room ----

    [Fact]
    public async Task Burak_in_the_room_is_not_emailed_about_a_draft_that_turns_ready_a_minute_later()
    {
        var burak = await SignIn(_burak);
        await burak.Post($"/projects/{_project}/opened");
        Later(TimeSpan.FromMinutes(1));
        SeedDraft(LeadDraftState.Ready);
        Assert.Empty(await Pass());

        // Gone for a while without opening it again: now it is mailed.
        Later(TimeSpan.FromMinutes(10));
        Assert.Single(await Pass());
    }

    [Fact]
    public async Task An_owner_in_the_room_is_not_emailed_about_Buraks_message_a_minute_later()
    {
        var ayse = await SignIn(_ayse);
        await ayse.Post($"/projects/{_project}/opened");
        Later(TimeSpan.FromMinutes(1));
        PostMessage(_burak, MessageAuthorKind.Person);
        var mails = await Pass();
        Assert.DoesNotContain(mails, m => m.To == "ayse@example.com");
        Assert.Contains(mails, m => m.To == "mehmet@example.com");
    }

    [Fact]
    public async Task Someone_who_keeps_the_room_open_is_still_in_it_after_several_minutes()
    {
        var burak = await SignIn(_burak);
        await burak.Post($"/projects/{_project}/opened");
        for (var minute = 0; minute < 6; minute++)
        {
            Later(TimeSpan.FromMinutes(1));
            await burak.Post($"/projects/{_project}/opened");
        }
        SeedDraft(LeadDraftState.Ready);
        Assert.Empty(await Pass());
    }

    [Fact]
    public async Task Burak_writing_a_message_does_not_email_Burak()
    {
        PostMessage(_burak, MessageAuthorKind.Person);
        Assert.DoesNotContain(await Pass(), m => m.To == "consultant@rooms.test");
    }

    [Fact]
    public async Task An_owners_reaction_on_a_statement_sends_nothing()
    {
        var statement = SeedStatement(SummaryGroup.Confirmed);
        React(_ayse, statement, version: 1);
        Assert.Empty(await Pass());
    }

    // ---- Helpers ----

    private void AssertDestination(SentMail mail, string section)
    {
        var address = $"{RoomsFactory.BaseUrl}/projects/{_project}{section}";
        Assert.Contains($"\n{address}\n", mail.Body);
        Assert.Contains($"href=\"{address}\"", mail.Html);
    }

    private void Later(TimeSpan by) => _f.Clock.Advance(by);

    private void Join(Guid project, Guid user, MemberRole role) =>
        _f.WithDb(db =>
        {
            db.ProjectMembers.Add(new ProjectMember
            {
                Id = Guid.NewGuid(), ProjectId = project, UserId = user, Role = role, JoinedAt = _f.Now,
            });
            db.SaveChanges();
            return 0;
        });

    private async Task<Person> SignIn(Guid userId)
    {
        var person = new Person(_app.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri(RoomsFactory.BaseUrl), AllowAutoRedirect = false, HandleCookies = true,
        }));
        Assert.Equal(HttpStatusCode.OK, (await person.Redeem(await _f.UserToken(userId))).StatusCode);
        return person;
    }

    // One worker pass, then every email so far.
    private async Task<List<SentMail>> Pass()
    {
        await _app.Services.GetRequiredService<NotificationWorker>().RunOnceAsync(CancellationToken.None);
        return await Settled();
    }

    private async Task<List<SentMail>> Settled()
    {
        var queue = _app.Services.GetRequiredService<EmailQueue>();
        for (var i = 0; i < 1000 && queue.Unfinished > 0; i++) await Task.Delay(10);
        Assert.Equal(0, queue.Unfinished);
        return _sender.Messages.ToList();
    }

    private void SeedDraft(LeadDraftState state, string text = "A draft") =>
        _f.WithDb(db =>
        {
            db.LeadDrafts.Add(new LeadDraft
            {
                Id = Guid.NewGuid(), ProjectId = _project, ConversationId = _conversation, State = state,
                Trigger = LeadDraftTrigger.Consultant, Text = text, CreatedAt = _f.Now, UpdatedAt = _f.Now,
            });
            db.SaveChanges();
            return 0;
        });

    private void SeedProposal() =>
        _f.WithDb(db =>
        {
            var run = new SummaryProposalRun
            {
                Id = Guid.NewGuid(), ProjectId = _project, ConversationId = _conversation,
                State = SummaryProposalRunState.Done, CreatedAt = _f.Now, UpdatedAt = _f.Now,
            };
            db.SummaryProposalRuns.Add(run);
            db.SummaryProposals.Add(new SummaryProposal
            {
                Id = Guid.NewGuid(), RunId = run.Id, ProjectId = _project, Action = SummaryProposalAction.Add,
                Group = SummaryGroup.Early, TextEn = "x", TextTr = "x", OriginalTextEn = "x", OriginalTextTr = "x",
                State = SummaryProposalState.Ready, CreatedAt = _f.Now,
            });
            db.SaveChanges();
            return 0;
        });

    private void SeedJoinRequest() =>
        _f.WithDb(db =>
        {
            db.JoinRequests.Add(new JoinRequest
            {
                Id = Guid.NewGuid(), ProjectId = _project, Name = "Someone", SecretHash = "x", CreatedAt = _f.Now,
                ExpiresAt = _f.Now.AddDays(1), State = JoinRequestState.Pending,
            });
            db.SaveChanges();
            return 0;
        });

    private void PostMessage(Guid? author, MessageAuthorKind kind, string text = "Hello there") =>
        _f.WithDb(db =>
        {
            db.Messages.Add(new Message
            {
                Id = Guid.NewGuid(), ConversationId = _conversation, AuthorKind = kind, AuthorId = author,
                Sequence = db.Messages.Count(m => m.ConversationId == _conversation) + 1,
                Text = text, CreatedAt = _f.Now,
            });
            db.SaveChanges();
            return 0;
        });

    private Guid SeedStatement(SummaryGroup group, string text = "They sell bread") =>
        _f.WithDb(db =>
        {
            var statement = new SummaryStatement
            {
                Id = Guid.NewGuid(), ProjectId = _project, Group = group, TextEn = text, TextTr = text,
                Source = SummarySource.Discussion, Version = 1, CreatedById = _burak, CreatedAt = _f.Now, UpdatedAt = _f.Now,
            };
            db.SummaryStatements.Add(statement);
            db.SaveChanges();
            return statement.Id;
        });

    private void React(Guid user, Guid statement, int version) =>
        _f.WithDb(db =>
        {
            db.SummaryReactions.Add(new SummaryReaction
            {
                Id = Guid.NewGuid(), StatementId = statement, UserId = user, Kind = SummaryReactionKind.Right,
                StatementVersion = version, CreatedAt = _f.Now, UpdatedAt = _f.Now,
            });
            db.SaveChanges();
            return 0;
        });
}

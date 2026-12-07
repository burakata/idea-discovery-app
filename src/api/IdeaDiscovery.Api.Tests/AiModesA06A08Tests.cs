using System.Net;
using IdeaDiscovery.Api.Data;
using static IdeaDiscovery.Api.Tests.AiModesTestSupport;
using static IdeaDiscovery.Api.Tests.ConversationsTestSupport;
using static IdeaDiscovery.Api.Tests.LeadHelpers;
using static IdeaDiscovery.Api.Tests.LeadTestSupport;

namespace IdeaDiscovery.Api.Tests;

// PRD §8 A06 (Off), A07 (Automatic), A08 (mention routing), the Milestone 2b exit
// (the AI never leaks an unapproved draft) and R06 (mode changes are authorised and
// logged), written against the M2b contract before the feature exists.
public class AiModesA06A08Tests
{
    private const string Marker = "ZQX-HIDDEN-DRAFT-5520";

    private static Task<Room> NewRoomOf(RoomsFactory f) => NewRoom(f, f);

    // ---- A06: Off ----

    [Fact]
    public async Task A06_off_an_owners_message_creates_no_draft_and_no_AI_message()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        await r.SetModeOk("off");

        await r.OwnerSays("We move stock by van.");

        Assert.Empty(await r.Burak.Drafts(r.ProjectId));
        Assert.Empty(r.FakeOf().Calls);
        await r.AssertOwnersSeeAssistantMessages(0);
        await r.AssertNothingWasDrafted();
    }

    [Fact]
    public async Task A06_off_chat_between_people_still_works_in_both_directions()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        await r.SetModeOk("off");

        var fromOwner = await r.OwnerSays("Hello from Ayse.");
        f.Tick();
        var fromBurak = await r.Burak.PostMessage(r.ProjectId, "Hello from Burak.");
        f.Tick();
        var fromOwner2 = await r.Owner2.PostMessage(r.ProjectId, "Hello from Mehmet.");

        foreach (var person in new[] { r.Owner1, r.Owner2, r.Burak })
        {
            var read = await person.ReadAny(r.ProjectId, r.Number);
            Assert.Equal([fromOwner.Id, fromBurak.Id, fromOwner2.Id], read.Select(m => m.Id));
            Assert.All(read, m => Assert.Equal("person", m.AuthorKind));
        }
        Assert.Empty(await r.Burak.Drafts(r.ProjectId));
        Assert.Empty(r.FakeOf().Calls);
    }

    [Fact]
    public async Task A06_off_asking_the_Lead_is_refused_with_ai_off()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        await r.SetModeOk("off");

        var ask = await r.Burak.Post(AskLeadUrl(r.ProjectId, r.Number));

        Assert.Equal(HttpStatusCode.Conflict, ask.StatusCode);
        Assert.Equal("ai_off", await r.Burak.ErrorCode(ask));
        Assert.Empty(await r.Burak.Drafts(r.ProjectId));
        Assert.Empty(r.FakeOf().Calls);
    }

    [Fact]
    public async Task A06_off_approving_or_redrafting_an_earlier_draft_is_refused_with_ai_off()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        f.QueueAnswer($"A proposal. {Marker}");
        await r.OwnerSays("We move stock by van.");
        var draft = await r.Burak.WaitForDraft(r.ProjectId);
        Assert.Equal("ready", draft.State);

        await r.SetModeOk("off");

        var approve = await r.Burak.Post(ApproveUrl(r.ProjectId, draft.Id), new { });
        var redraft = await r.Burak.Post(RedraftUrl(r.ProjectId, draft.Id));
        Assert.Equal(HttpStatusCode.Conflict, approve.StatusCode);
        Assert.Equal("ai_off", await r.Burak.ErrorCode(approve));
        Assert.Equal(HttpStatusCode.Conflict, redraft.StatusCode);
        Assert.Equal("ai_off", await r.Burak.ErrorCode(redraft));
        await r.AssertOwnersSeeAssistantMessages(0);
        await r.AssertOwnersSeeNothingOf(Marker);
    }

    [Fact]
    public async Task A06_switching_to_off_closes_a_ready_draft()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        f.QueueAnswer($"A proposal. {Marker}");
        await r.OwnerSays("We move stock by van.");
        var draft = await r.Burak.WaitForDraft(r.ProjectId);
        Assert.Equal("ready", draft.State);

        await r.SetModeOk("off");

        Assert.Equal("closed", Assert.Single(await r.Burak.Drafts(r.ProjectId)).State);
        await r.AssertOwnersSeeAssistantMessages(0);
        await r.AssertOwnersSeeNothingOf(Marker);
    }

    [Fact]
    public async Task A06_switching_to_off_while_the_Lead_is_writing_closes_the_draft_and_posts_nothing()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        await r.SetModeOk("automatic");
        var gate = r.HoldNextAnswer();
        await r.OwnerSays("We move stock by van.");
        await r.WaitForModelCalls(1);

        await r.SetModeOk("off");
        var closed = Assert.Single(await r.Burak.Drafts(r.ProjectId));
        Assert.Equal("closed", closed.State);
        gate.Release($"Too late. {Marker}");

        // The worker handles drafts in order: once a later draft is finished, the late
        // answer has been dealt with.
        await r.SetModeOk("review");
        f.QueueAnswer("Later draft.");
        await r.OwnerSays("One more thing.");
        await r.Burak.WaitForDraft(r.ProjectId, closed.Id);

        Assert.Equal("closed", (await r.Burak.Drafts(r.ProjectId)).Single(d => d.Id == closed.Id).State);
        await r.AssertOwnersSeeAssistantMessages(0);
        await r.AssertOwnersSeeNothingOf(Marker);
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("burak")]
    public async Task A06_off_an_at_Lead_mention_calls_nothing(string author)
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        await r.SetModeOk("off");

        f.Tick();
        var person = author == "owner" ? r.Owner1 : r.Burak;
        await person.PostMessage(r.ProjectId, "@Lead what do you think?");

        Assert.Empty(await r.Burak.Drafts(r.ProjectId));
        Assert.Empty(r.FakeOf().Calls);
        await r.AssertOwnersSeeAssistantMessages(0);
        await r.AssertNothingWasDrafted();
    }

    [Fact]
    public async Task A06_owners_see_only_whether_the_assistant_is_paused_and_Burak_sees_the_mode()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);

        foreach (var (mode, paused) in new[] { ("review", false), ("off", true), ("automatic", false), ("review", false) })
        {
            await r.SetModeOk(mode);
            foreach (var owner in new[] { r.Owner1, r.Owner2 })
            {
                var c = await owner.ConversationObject(r.ProjectId, r.Number);
                Assert.Equal(paused, c.GetProperty("aiPaused").GetBoolean());
                Assert.False(c.TryGetProperty("aiMode", out _), "an owner's read must not carry aiMode");
                Assert.DoesNotContain("aiMode", await owner.Http.GetStringAsync(ConversationsUrl(r.ProjectId)));
            }
            var b = await r.Burak.ConversationObject(r.ProjectId, r.Number);
            Assert.Equal(mode, b.GetProperty("aiMode").GetString());
            Assert.Equal(paused, b.GetProperty("aiPaused").GetBoolean());
        }
    }

    // ---- A07: Automatic ----

    // Part of A07 about the shared summary ("changes are never silently confirmed") comes
    // with the summary itself, in summary part 2: the server has no summary yet. Here: the
    // Lead's chat reply is posted without approval, and nothing else is created.
    [Fact]
    public async Task A07_automatic_a_reply_is_posted_to_everyone_without_any_approval_and_recorded()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        await r.SetModeOk("automatic");
        const string reply = "Thank you. Who moves the stock today?";
        f.QueueAnswer(reply);

        var posted = await r.OwnerSays("We move stock by van.");
        var draft = await r.Burak.WaitForState(r.ProjectId, "published");

        Assert.Equal(reply, draft.Text);
        Assert.Equal("owner_message", draft.Trigger);
        Assert.Equal(posted.Id, draft.AnswersMessageId);
        var extra = await r.Burak.Extra(r.ProjectId, draft.Id);
        Assert.Equal("automatic", extra.Mode);
        Assert.NotNull(extra.PublishedMessageId);

        foreach (var person in new[] { r.Owner1, r.Owner2, r.Burak })
        {
            var read = await person.ReadAny(r.ProjectId, r.Number);
            Assert.Equal(["person", "assistant"], read.Select(m => m.AuthorKind));
            Assert.Equal(extra.PublishedMessageId, read[1].Id);
            Assert.Equal(reply, read[1].Text);
        }
        // Nothing but chat messages and the one draft exist.
        Assert.Single(await r.Burak.Drafts(r.ProjectId));
        Assert.Equal(2, f.WithDb(db => db.Messages.Count()));

        var audit = Assert.Single(f.WithDb(db => db.AuditEvents.Where(a => a.Action == "lead_auto_published").ToList()));
        Assert.Equal(r.ProjectId, audit.ProjectId);
        Assert.Contains(extra.PublishedMessageId!.Value.ToString(), audit.Details);
    }

    [Fact]
    public async Task A07_automatic_when_the_Lead_holds_back_nothing_is_posted()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        await r.SetModeOk("automatic");
        f.QueueAnswer($"{Marker} NO_PUBLIC_REPLY");

        await r.OwnerSays("We move stock by van.");
        var draft = await r.Burak.WaitForState(r.ProjectId, "no_reply");

        Assert.Equal("no_reply", draft.State);
        Assert.Null((await r.Burak.Extra(r.ProjectId, draft.Id)).PublishedMessageId);
        await r.AssertOwnersSeeAssistantMessages(0);
        await r.AssertOwnersSeeNothingOf(Marker, "NO_PUBLIC_REPLY");
    }

    [Fact]
    public async Task A07_automatic_a_message_that_arrives_while_the_Lead_writes_holds_the_reply_for_the_queue()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        await r.SetModeOk("automatic");
        var gate = r.HoldNextAnswer();
        await r.OwnerSays("We move stock by van.");
        await r.WaitForModelCalls(1);

        f.Tick();
        await r.Burak.PostMessage(r.ProjectId, "Ayse, how many vans?"); // No @Lead: starts no draft.
        gate.Release($"An answer to the old message. {Marker}");
        var draft = await r.Burak.WaitForState(r.ProjectId, "ready");

        Assert.True(draft.Stale);
        Assert.Null((await r.Burak.Extra(r.ProjectId, draft.Id)).PublishedMessageId);
        await r.AssertOwnersSeeAssistantMessages(0);
        await r.AssertOwnersSeeNothingOf(Marker);
    }

    [Fact]
    public async Task A07_automatic_Burak_asking_the_Lead_always_gives_a_draft_for_the_queue()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        await r.SetModeOk("automatic");
        f.QueueAnswer($"For the queue. {Marker}");

        var ask = await r.Burak.Post(AskLeadUrl(r.ProjectId, r.Number));
        Assert.Equal(HttpStatusCode.Accepted, ask.StatusCode);
        var draft = await r.Burak.WaitForState(r.ProjectId, "ready");

        Assert.Equal("consultant", draft.Trigger);
        Assert.Null((await r.Burak.Extra(r.ProjectId, draft.Id)).PublishedMessageId);
        await r.AssertOwnersSeeAssistantMessages(0);
        await r.AssertOwnersSeeNothingOf(Marker);
    }

    [Fact]
    public async Task A07_switching_to_automatic_leaves_a_ready_draft_in_the_queue_unposted()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        f.QueueAnswer($"Proposal. {Marker}");
        await r.OwnerSays("We move stock by van.");
        var draft = await r.Burak.WaitForDraft(r.ProjectId);
        Assert.Equal("ready", draft.State);

        await r.SetModeOk("automatic");

        var after = Assert.Single(await r.Burak.Drafts(r.ProjectId));
        Assert.Equal("ready", after.State);
        Assert.Equal("review", (await r.Burak.Extra(r.ProjectId, draft.Id)).Mode);
        await r.AssertOwnersSeeAssistantMessages(0);
        await r.AssertOwnersSeeNothingOf(Marker);
    }

    [Fact]
    public async Task A07_a_draft_started_in_review_is_not_posted_when_the_mode_became_automatic_meanwhile()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        var gate = r.HoldNextAnswer();
        await r.OwnerSays("We move stock by van.");
        await r.WaitForModelCalls(1);

        await r.SetModeOk("automatic");
        gate.Release($"Written in review. {Marker}");
        var draft = await r.Burak.WaitForState(r.ProjectId, "ready");

        Assert.Equal("review", (await r.Burak.Extra(r.ProjectId, draft.Id)).Mode);
        await r.AssertOwnersSeeAssistantMessages(0);
        await r.AssertOwnersSeeNothingOf(Marker);
    }

    [Fact]
    public async Task A07_a_published_draft_cannot_be_approved_rejected_or_redrafted()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        await r.SetModeOk("automatic");
        await r.OwnerSays("We move stock by van.");
        var draft = await r.Burak.WaitForState(r.ProjectId, "published");

        foreach (var url in new[]
                 {
                     ApproveUrl(r.ProjectId, draft.Id), RejectUrl(r.ProjectId, draft.Id), RedraftUrl(r.ProjectId, draft.Id),
                 })
        {
            var response = await r.Burak.Post(url, new { });
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal("draft_not_ready", await r.Burak.ErrorCode(response));
        }
        Assert.Equal("published", Assert.Single(await r.Burak.Drafts(r.ProjectId)).State);
        await r.AssertOwnersSeeAssistantMessages(1);
    }

    [Fact]
    public async Task A07_automatic_a_draft_past_the_cap_fails_with_cap_reached_and_posts_nothing()
    {
        using var f = new RoomsFactory();
        using var host = f.WithWebHostBuilder(b => b.UseSetting("Ai:MaxDraftsPerProjectPerHour", "1"));
        var r = await NewRoom(host, f);
        await r.SetModeOk("automatic");
        await r.OwnerSays("First message.");
        var first = await r.Burak.WaitForState(r.ProjectId, "published");

        await r.OwnerSays("Second message.");
        var capped = await r.Burak.WaitForDraft(r.ProjectId, first.Id);

        Assert.Equal("failed", capped.State);
        Assert.Equal("cap_reached", capped.FailureReason);
        Assert.Single(r.FakeOf().Calls);
        await r.AssertOwnersSeeAssistantMessages(1);
    }

    // ---- A08: mentions ----

    [Theory]
    [InlineData("@Lead")]
    [InlineData("@lead what do you think?")]
    [InlineData("@LEAD")]
    [InlineData("Ayse here, @Lead, can you help?")]
    [InlineData("Do you agree @Lead.")]
    public async Task A08_an_owners_at_Lead_gives_exactly_one_mention_draft_that_follows_review(string text)
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        f.QueueAnswer($"Happy to help. {Marker}");

        var posted = await r.OwnerSays(text);
        var draft = await r.Burak.WaitForDraft(r.ProjectId);

        Assert.Equal("ready", draft.State);
        Assert.Equal("mention", draft.Trigger);
        Assert.Equal(posted.Id, draft.AnswersMessageId);
        Assert.Single(await r.Burak.Drafts(r.ProjectId));
        Assert.Single(r.FakeOf().Calls);
        await r.AssertOwnersSeeAssistantMessages(0);
        await r.AssertOwnersSeeNothingOf(Marker);
    }

    [Fact]
    public async Task A08_automatic_an_owners_at_Lead_is_answered_in_chat_once()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        await r.SetModeOk("automatic");
        f.QueueAnswer("Yes, I can help.");

        await r.OwnerSays("@Lead can you help?");
        var draft = await r.Burak.WaitForState(r.ProjectId, "published");

        Assert.Equal("mention", draft.Trigger);
        Assert.Single(await r.Burak.Drafts(r.ProjectId));
        Assert.Single(r.FakeOf().Calls);
        await r.AssertOwnersSeeAssistantMessages(1);
    }

    [Fact]
    public async Task A08_Burak_can_call_the_Lead_with_at_Lead_and_his_other_messages_start_nothing()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        f.Tick();
        await r.Burak.PostMessage(r.ProjectId, "Just a note to Ayse.");
        f.Tick();
        var call = await r.Burak.PostMessage(r.ProjectId, "@Lead please recap.");

        var draft = await r.Burak.WaitForDraft(r.ProjectId);

        Assert.Equal("mention", draft.Trigger);
        Assert.Equal(call.Id, draft.AnswersMessageId);
        Assert.Single(await r.Burak.Drafts(r.ProjectId));
        Assert.Single(r.FakeOf().Calls);
    }

    [Theory]
    [InlineData("@Leader what now?")]
    [InlineData("@Leadership matters here.")]
    public async Task A08_a_name_that_only_starts_like_Lead_is_an_ordinary_message(string text)
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);

        await r.OwnerSays(text);
        var draft = await r.Burak.WaitForDraft(r.ProjectId);

        Assert.Equal("owner_message", draft.Trigger);
        Assert.Single(await r.Burak.Drafts(r.ProjectId));
    }

    [Theory]
    [InlineData("review", "@Clarity Reviewer please look at this.")]
    [InlineData("review", "@ClarityReviewer please look at this.")]
    [InlineData("review", "@Reviewer what do you think?")]
    [InlineData("review", "@Specialist what do you think?")]
    [InlineData("automatic", "@Clarity Reviewer please look at this.")]
    [InlineData("automatic", "@Specialist what do you think?")]
    public async Task A08_an_owner_cannot_summon_another_agent_and_the_message_is_an_ordinary_one(string mode, string text)
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        await r.SetModeOk(mode);
        f.QueueAnswer("Thank you. Who moves the stock today?");

        await r.OwnerSays(text);
        var draft = await r.Burak.WaitForDraft(r.ProjectId);

        Assert.Equal("owner_message", draft.Trigger);
        Assert.Single(await r.Burak.Drafts(r.ProjectId));
        Assert.Single(r.FakeOf().Calls);
        await r.AssertOwnersSeeAssistantMessages(mode == "automatic" ? 1 : 0);
    }

    // ---- Milestone 2b exit: no leak ----

    [Fact]
    public async Task M2b_owners_never_read_the_text_of_a_draft_that_was_not_posted_in_any_mode()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        var markers = new List<string>();
        string Next(string kind) { var m = $"{Marker}-{kind}"; markers.Add(m); return m; }

        // review: a ready draft
        f.QueueAnswer(Next("ready"));
        await r.OwnerSays("We move stock by van.");
        var ready = await r.Burak.WaitForDraft(r.ProjectId);
        Assert.Equal("ready", ready.State);
        await r.AssertOwnersSeeNothingOf(markers.ToArray());

        // off: the same draft is closed
        await r.SetModeOk("off");
        await r.AssertOwnersSeeNothingOf(markers.ToArray());

        // automatic: a held-back reply, a draft for Burak's Ask, a reply held as stale
        await r.SetModeOk("automatic");
        f.QueueAnswer($"{Next("holdback")} NO_PUBLIC_REPLY");
        await r.OwnerSays("We also use a yard.");
        await r.Burak.WaitForState(r.ProjectId, "no_reply");
        await r.AssertOwnersSeeNothingOf(markers.ToArray());

        f.QueueAnswer(Next("ask"));
        Assert.Equal(HttpStatusCode.Accepted, (await r.Burak.Post(AskLeadUrl(r.ProjectId, r.Number))).StatusCode);
        var asked = await r.Burak.WaitForState(r.ProjectId, "ready");
        await r.AssertOwnersSeeNothingOf(markers.ToArray());
        Assert.Equal(HttpStatusCode.NoContent, (await r.Burak.Post(RejectUrl(r.ProjectId, asked.Id))).StatusCode);

        var gate = r.HoldNextAnswer();
        await r.OwnerSays("And two forklifts.");
        await r.WaitForModelCalls(4);
        f.Tick();
        await r.Burak.PostMessage(r.ProjectId, "Noted.");
        gate.Release(Next("stale"));
        await r.Burak.WaitForState(r.ProjectId, "ready");
        await r.AssertOwnersSeeNothingOf(markers.ToArray());
        await r.AssertOwnersSeeAssistantMessages(0);
    }

    [Theory]
    [InlineData("review")]
    [InlineData("automatic")]
    public async Task M2b_every_draft_and_mode_route_is_refused_to_owners_and_signed_out_people(string mode)
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        await r.SetModeOk(mode);
        f.QueueAnswer($"Draft. {Marker}");
        await r.Burak.Post(AskLeadUrl(r.ProjectId, r.Number));
        var draft = await r.Burak.WaitForState(r.ProjectId, "ready");
        var signedOut = f.NewPerson();

        foreach (var (person, expected) in new[]
                 {
                     (r.Owner1, HttpStatusCode.Forbidden),
                     (r.Owner2, HttpStatusCode.Forbidden),
                     (signedOut, HttpStatusCode.Unauthorized),
                 })
        {
            var responses = new[]
            {
                await person.Http.GetAsync(DraftsUrl(r.ProjectId)),
                await person.SetAiMode(r.ProjectId, r.Number, "off"),
                await person.SetAiMode(r.ProjectId, r.Number, "automatic"),
                await person.Post(AskLeadUrl(r.ProjectId, r.Number)),
                await person.Post(ApproveUrl(r.ProjectId, draft.Id), new { text = "Published by an owner." }),
                await person.Post(RejectUrl(r.ProjectId, draft.Id)),
                await person.Post(RedraftUrl(r.ProjectId, draft.Id)),
            };
            foreach (var response in responses)
            {
                Assert.Equal(expected, response.StatusCode);
                Assert.DoesNotContain(Marker, await response.Content.ReadAsStringAsync());
            }
        }

        Assert.Equal(mode, await r.ModeSeenByBurak());
        Assert.Equal("ready", Assert.Single(await r.Burak.Drafts(r.ProjectId)).State);
        await r.AssertOwnersSeeAssistantMessages(0);
        await r.AssertOwnersSeeNothingOf(Marker, "Published by an owner.");
    }

    // ---- R06: the mode route ----

    [Fact]
    public async Task R06_new_conversations_start_in_review_and_the_mode_belongs_to_one_conversation()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        Assert.Equal("review", await r.ModeSeenByBurak());
        await r.SetModeOk("off");

        Assert.Equal(HttpStatusCode.NoContent, (await r.Burak.Post(FinishUrl(r.ProjectId))).StatusCode);
        await r.Burak.Post(StartUrl(r.ProjectId));

        var second = (await r.Burak.Conversations(r.ProjectId)).Single(c => c.State == "active").Number;
        Assert.NotEqual(r.Number, second);
        Assert.Equal("review", await r.ModeSeenByBurak(second));
        Assert.Equal("off", await r.ModeSeenByBurak(r.Number));
        var owner = await r.Owner1.ConversationObject(r.ProjectId, second);
        Assert.False(owner.GetProperty("aiPaused").GetBoolean());
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"mode":null}""")]
    [InlineData("""{"mode":""}""")]
    [InlineData("""{"mode":"Off"}""")]
    [InlineData("""{"mode":"AUTOMATIC"}""")]
    [InlineData("""{"mode":"auto"}""")]
    [InlineData("""{"mode":"paused"}""")]
    [InlineData("""{"mode":3}""")]
    public async Task R06_a_missing_or_unknown_mode_is_refused_with_invalid_mode_and_changes_nothing(string json)
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        var body = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(json);

        var response = await r.Burak.Post(AiModeUrl(r.ProjectId, r.Number), body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_mode", await r.Burak.ErrorCode(response));
        Assert.Equal("review", await r.ModeSeenByBurak());
        Assert.Empty(f.WithDb(db => db.AuditEvents.Where(a => a.Action == "ai_mode_changed").ToList()));
    }

    [Fact]
    public async Task R06_signed_out_unknown_project_and_unknown_conversation_are_refused()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);

        var signedOut = await f.NewPerson().SetAiMode(r.ProjectId, r.Number, "off");
        var unknownProject = await r.Burak.SetAiMode(Guid.NewGuid(), 1, "off");
        var unknownNumber = await r.Burak.SetAiMode(r.ProjectId, r.Number + 41, "off");

        Assert.Equal(HttpStatusCode.Unauthorized, signedOut.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknownProject.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknownNumber.StatusCode);
        Assert.Equal("review", await r.ModeSeenByBurak());
    }

    [Fact]
    public async Task R06_a_finished_conversations_mode_cannot_change()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        Assert.Equal(HttpStatusCode.NoContent, (await r.Burak.Post(FinishUrl(r.ProjectId))).StatusCode);

        var response = await r.Burak.SetAiMode(r.ProjectId, r.Number, "off");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("conversation_not_active", await r.Burak.ErrorCode(response));
        Assert.Equal("review", await r.ModeSeenByBurak());
    }

    [Fact]
    public async Task R06_each_real_change_is_logged_once_and_setting_the_same_mode_again_logs_nothing()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        List<AuditEvent> Changes() =>
            f.WithDb(db => db.AuditEvents.Where(a => a.Action == "ai_mode_changed").OrderBy(a => a.CreatedAt).ToList());

        await r.SetModeOk("off");
        await r.SetModeOk("off");
        Assert.Single(Changes());

        f.Tick();
        await r.SetModeOk("automatic");
        await r.SetModeOk("automatic");

        var changes = Changes();
        Assert.Equal(2, changes.Count);
        Assert.Contains("review -> off", changes[0].Details);
        Assert.Contains("off -> automatic", changes[1].Details);
        Assert.All(changes, a =>
        {
            Assert.Equal(r.ProjectId, a.ProjectId);
            Assert.Equal(f.ConsultantId(), a.ActorUserId);
        });
    }

    [Fact]
    public async Task R06_a_refused_owner_attempt_changes_nothing_and_logs_no_mode_change()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);

        var response = await r.Owner1.SetAiMode(r.ProjectId, r.Number, "off");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("review", await r.ModeSeenByBurak());
        Assert.Empty(f.WithDb(db => db.AuditEvents.Where(a => a.Action == "ai_mode_changed").ToList()));
    }
}

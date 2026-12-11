using System.Net;
using System.Text.Json;
using IdeaDiscovery.Api.Lead;
using static IdeaDiscovery.Api.Tests.AiModesTestSupport;
using static IdeaDiscovery.Api.Tests.ConversationsTestSupport;
using static IdeaDiscovery.Api.Tests.LeadHelpers;
using static IdeaDiscovery.Api.Tests.LeadTestSupport;
using static IdeaDiscovery.Api.Tests.SpecialistRunsTestSupport;

namespace IdeaDiscovery.Api.Tests;

// PRD R17: Burak's facilitator controls. A command asks the Lead (or the Clarity Reviewer) with one of
// the Playbook's instructions; "stay high-level" is an ongoing per-conversation setting. Burak's only,
// and nothing reaches owners unless he approves it.
public class FacilitatorControlsTests
{
    private const string Reviewer = "clarity_reviewer";
    private const string Domain = "domain_specialist";

    private static Task<Room> NewRoomOf(RoomsFactory f) => NewRoom(f, f);

    private static string StayUrl(Guid projectId, int number) =>
        $"/consultant/projects/{projectId}/conversations/{number}/stay-high-level";

    private static Task<HttpResponseMessage> Ask(Person p, Guid projectId, int number, string? command) =>
        p.Post(AskLeadUrl(projectId, number), command is null ? null : new { command });

    private static Task<HttpResponseMessage> Stay(Person p, Guid projectId, int number, bool on) =>
        p.Post(StayUrl(projectId, number), new { on });

    // Burak writes without calling the Lead, so no draft is open when he asks.
    private static async Task BurakSays(Room r, string text)
    {
        r.F.Tick();
        await r.Burak.PostMessage(r.ProjectId, text);
    }

    private static bool Carries(LeadModelRequest call, string command) =>
        call.Context.Contains($"<facilitator_instruction command=\"{command}\"");

    // ---- access ----

    [Fact]
    public async Task Owners_are_refused_and_strangers_are_signed_out_on_all_three_routes()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        var stranger = f.NewPerson();
        var calls = f.Fake().Calls.Count;

        foreach (var owner in new[] { r.Owner1, r.Owner2 })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await Ask(owner, r.ProjectId, r.Number, "clarify")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await owner.Post(RunsUrl(r.ProjectId), new { role = Reviewer, focus = "find-gaps" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Stay(owner, r.ProjectId, r.Number, true)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await Ask(stranger, r.ProjectId, r.Number, "clarify")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.Post(RunsUrl(r.ProjectId), new { role = Reviewer, focus = "find-gaps" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Stay(stranger, r.ProjectId, r.Number, true)).StatusCode);

        Assert.Equal(calls, f.Fake().Calls.Count);
        Assert.Empty(await r.Burak.Drafts(r.ProjectId));
        Assert.False((await r.Burak.ConversationObject(r.ProjectId, r.Number)).GetProperty("stayHighLevel").GetBoolean());
    }

    [Fact]
    public async Task Another_project_is_not_found_on_all_three_routes()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        var missing = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.NotFound, (await Ask(r.Burak, missing, 1, "clarify")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await r.Burak.Post(RunsUrl(missing), new { role = Reviewer, focus = "find-gaps" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Stay(r.Burak, missing, 1, true)).StatusCode);
    }

    // ---- Lead commands ----

    [Theory]
    [InlineData("clarify")]
    [InlineData("real-example")]
    [InlineData("pause-questions")]
    [InlineData("correct")]
    public async Task A_command_reaches_the_model_and_the_draft_waits_for_Burak(string command)
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        await BurakSays(r, "We move stock by van.");
        f.QueueAnswer("A question for the owners?");

        var response = await Ask(r.Burak, r.ProjectId, r.Number, command);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var draft = await r.Burak.WaitForDraft(r.ProjectId);

        Assert.Equal("ready", draft.State);
        Assert.True(Carries(f.Fake().Calls.Last(), command));
        // The draft records the facilitator file's wording next to the Lead's.
        Assert.Contains("+", f.WithDb(db => db.LeadDrafts.Select(d => d.PromptVersion).Single()));
        var listed = (await r.Burak.Http.GetStringAsync(DraftsUrl(r.ProjectId)));
        Assert.Contains($"\"command\":\"{command}\"", listed);
        await r.AssertOwnersSeeAssistantMessages(0);
    }

    [Fact]
    public async Task A_plain_ask_has_no_command_and_an_unknown_one_is_a_400()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        foreach (var bad in new[] { "find-gaps", "summarise", "stay-high-level", "nonsense", "" })
            Assert.Equal(HttpStatusCode.BadRequest, (await Ask(r.Burak, r.ProjectId, r.Number, bad)).StatusCode);
        Assert.Empty(await r.Burak.Drafts(r.ProjectId));
        Assert.Empty(f.Fake().Calls);

        f.QueueAnswer("Plain question?");
        Assert.Equal(HttpStatusCode.Accepted, (await Ask(r.Burak, r.ProjectId, r.Number, null)).StatusCode);
        await r.Burak.WaitForDraft(r.ProjectId);
        Assert.DoesNotContain("facilitator_instruction", f.Fake().Calls.Single().Context);
    }

    [Fact]
    public async Task A_command_is_refused_when_ai_is_off_or_the_conversation_has_finished()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        await r.SetModeOk("off");
        var off = await Ask(r.Burak, r.ProjectId, r.Number, "clarify");
        Assert.Equal(HttpStatusCode.Conflict, off.StatusCode);
        Assert.Equal("ai_off", await r.Burak.ErrorCode(off));

        await r.SetModeOk("review");
        Assert.Equal(HttpStatusCode.NoContent, (await r.Burak.Post(FinishUrl(r.ProjectId))).StatusCode);
        var finished = await Ask(r.Burak, r.ProjectId, r.Number, "clarify");
        Assert.Equal(HttpStatusCode.Conflict, finished.StatusCode);
        Assert.Equal("conversation_not_active", await r.Burak.ErrorCode(finished));
    }

    [Fact]
    public async Task A_redraft_keeps_the_command()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        await BurakSays(r, "We move stock by van.");
        f.QueueAnswer("NO_PUBLIC_REPLY"); // a no-reply draft can be redrafted
        await Ask(r.Burak, r.ProjectId, r.Number, "real-example");
        var first = await r.Burak.WaitForDraft(r.ProjectId);
        Assert.Equal("no_reply", first.State);

        f.QueueAnswer("Could you walk me through one example?");
        var redraft = await r.Burak.Post(RedraftUrl(r.ProjectId, first.Id));
        Assert.Equal(HttpStatusCode.Accepted, redraft.StatusCode);
        var second = await r.Burak.WaitForDraft(r.ProjectId, first.Id);

        Assert.Equal("ready", second.State);
        Assert.True(Carries(f.Fake().Calls.Last(), "real-example"));
        Assert.Contains("\"command\":\"real-example\"", await r.Burak.Http.GetStringAsync(DraftsUrl(r.ProjectId)));
    }

    [Fact]
    public async Task Pause_questions_may_end_in_no_reply_and_posts_nothing()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        await BurakSays(r, "We move stock by van.");
        f.QueueAnswer("NO_PUBLIC_REPLY");

        await Ask(r.Burak, r.ProjectId, r.Number, "pause-questions");
        var draft = await r.Burak.WaitForDraft(r.ProjectId);

        Assert.Equal("no_reply", draft.State);
        Assert.Null(draft.Text);
        await r.AssertOwnersSeeAssistantMessages(0);
        Assert.Empty(await r.Burak.AssistantMessages(r));
    }

    [Fact]
    public async Task In_automatic_mode_a_command_draft_waits_for_Burak()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        await r.SetModeOk("automatic");
        f.QueueAnswer("An automatic reply to the owner.");
        await r.OwnerSays("We move stock by van."); // answered by itself: queue one and let it post
        await WaitUntil(() => r.Burak.AssistantMessages(r).GetAwaiter().GetResult().Count == 1, "the automatic reply");

        f.QueueAnswer("A command question?");
        await Ask(r.Burak, r.ProjectId, r.Number, "clarify");
        var draft = await r.Burak.WaitForDraft(r.ProjectId);

        Assert.Equal("ready", draft.State);
        Assert.Equal("consultant", draft.Trigger);
        Assert.Single(await r.Burak.AssistantMessages(r));
    }

    [Fact]
    public async Task Asking_with_a_command_is_audited_with_the_command()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        f.QueueAnswer("Question?");
        await Ask(r.Burak, r.ProjectId, r.Number, "correct");
        await r.Burak.WaitForDraft(r.ProjectId);

        var details = f.WithDb(db => db.AuditEvents.Where(a => a.Action == "lead_asked").Select(a => a.Details).Single());
        Assert.Contains("command:correct", details);
    }

    // ---- reviewer focus ----

    [Theory]
    [InlineData("find-gaps")]
    [InlineData("check-agreement")]
    [InlineData("review-pacing")]
    public async Task A_focus_reaches_the_reviewer_and_shows_in_the_run(string focus)
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        await r.SetModeOk("off"); // allowed in every mode
        await r.OwnerSays("Orders reach us by phone.");

        var response = await r.Burak.Post(RunsUrl(r.ProjectId), new { role = Reviewer, focus });
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var id = (await r.Burak.Json(response)).GetProperty("run").GetProperty("id").GetGuid();
        var run = await r.Burak.WaitForAgentRun(r.ProjectId, id);

        Assert.Equal("done", run.GetProperty("state").GetString());
        Assert.Equal(focus, run.GetProperty("purpose").GetString());
        Assert.True(Carries(f.Fake().Calls.Last(), focus));
    }

    [Fact]
    public async Task A_focus_on_the_domain_specialist_or_an_unknown_focus_is_a_400()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);

        Assert.Equal(HttpStatusCode.BadRequest,
            (await r.Burak.Post(RunsUrl(r.ProjectId), new { role = Domain, topic = "pallets", focus = "find-gaps" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await r.Burak.Post(RunsUrl(r.ProjectId), new { role = Reviewer, focus = "clarify" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await r.Burak.Post(RunsUrl(r.ProjectId), new { role = Reviewer, focus = "nonsense" })).StatusCode);
        Assert.Empty(await r.Burak.ReadRuns(r.ProjectId));
    }

    // ---- stay high-level ----

    [Fact]
    public async Task While_on_every_Lead_request_carries_it_and_after_off_none_does()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        var on = await Stay(r.Burak, r.ProjectId, r.Number, true);
        Assert.Equal(HttpStatusCode.OK, on.StatusCode);
        Assert.True((await r.Burak.ConversationObject(r.ProjectId, r.Number)).GetProperty("stayHighLevel").GetBoolean());

        // A review-mode reply to an owner.
        f.QueueAnswer("Review reply?");
        var first = await r.OwnerSays("We move stock by van.");
        var d1 = await r.Burak.WaitForDraft(r.ProjectId);
        Assert.True(Carries(f.Fake().Calls.Last(), "stay-high-level"));

        // An @Lead mention, from Burak.
        await r.Burak.Post(RejectUrl(r.ProjectId, d1.Id));
        f.QueueAnswer("Mention reply?");
        f.Tick();
        await r.Burak.PostMessage(r.ProjectId, "@Lead what do you think?");
        await r.Burak.WaitForDraft(r.ProjectId, d1.Id);
        Assert.True(Carries(f.Fake().Calls.Last(), "stay-high-level"));

        // A command carries both.
        var d2 = (await r.Burak.Drafts(r.ProjectId)).First();
        await r.Burak.Post(RejectUrl(r.ProjectId, d2.Id));
        f.QueueAnswer("Command question?");
        await Ask(r.Burak, r.ProjectId, r.Number, "clarify");
        await r.Burak.WaitForDraft(r.ProjectId, d1.Id, d2.Id);
        var withBoth = f.Fake().Calls.Last();
        Assert.True(Carries(withBoth, "clarify") && Carries(withBoth, "stay-high-level"));

        // An Automatic reply.
        var d3 = (await r.Burak.Drafts(r.ProjectId)).First();
        await r.Burak.Post(RejectUrl(r.ProjectId, d3.Id));
        await r.SetModeOk("automatic");
        var before = f.Fake().Calls.Count;
        f.QueueAnswer("Automatic reply.");
        await r.OwnerSays("And we also use a trailer.");
        await WaitUntil(() => f.Fake().Calls.Count > before, "the automatic call");
        Assert.True(Carries(f.Fake().Calls.Last(), "stay-high-level"));
        await WaitUntil(() => r.Burak.AssistantMessages(r).GetAwaiter().GetResult().Count == 1, "the automatic reply");

        // Off: gone.
        Assert.Equal(HttpStatusCode.OK, (await Stay(r.Burak, r.ProjectId, r.Number, false)).StatusCode);
        before = f.Fake().Calls.Count;
        f.QueueAnswer("Another automatic reply.");
        await r.OwnerSays("Deliveries are weekly.");
        await WaitUntil(() => f.Fake().Calls.Count > before, "the next call");
        Assert.DoesNotContain("stay-high-level", f.Fake().Calls.Last().Context);
    }

    [Fact]
    public async Task Stay_high_level_is_audited_and_refused_in_a_finished_conversation()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        await Stay(r.Burak, r.ProjectId, r.Number, true);
        await Stay(r.Burak, r.ProjectId, r.Number, false);

        var details = f.WithDb(db => db.AuditEvents.Where(a => a.Action == "stay_high_level_changed")
            .OrderBy(a => a.CreatedAt).Select(a => a.Details!).ToList());
        Assert.Equal(2, details.Count);
        Assert.Contains(details, d => d.EndsWith(" on"));
        Assert.Contains(details, d => d.EndsWith(" off"));

        Assert.Equal(HttpStatusCode.BadRequest, (await r.Burak.Post(StayUrl(r.ProjectId, r.Number), new { on = "yes" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await r.Burak.Post(FinishUrl(r.ProjectId))).StatusCode);
        var refused = await Stay(r.Burak, r.ProjectId, r.Number, true);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("conversation_not_active", await r.Burak.ErrorCode(refused));
    }

    // ---- owners ----

    [Fact]
    public async Task Owners_reads_carry_no_command_focus_or_setting()
    {
        using var f = new RoomsFactory();
        var r = await NewRoomOf(f);
        await Stay(r.Burak, r.ProjectId, r.Number, true);
        f.QueueAnswer("Command question?");
        await BurakSays(r, "We move stock by van.");
        await Ask(r.Burak, r.ProjectId, r.Number, "clarify");
        await r.Burak.Post(RunsUrl(r.ProjectId), new { role = Reviewer, focus = "review-pacing" });

        foreach (var owner in new[] { r.Owner1, r.Owner2 })
        {
            var raw = await owner.EverythingRead(r.ProjectId, r.Number)
                + await owner.Http.GetStringAsync($"/projects/{r.ProjectId}/summary");
            foreach (var hidden in new[] { "stayHighLevel", "stay-high-level", "command", "focus", "review-pacing", "clarify" })
                Assert.DoesNotContain(hidden, raw);
        }
    }

    // ---- the prompt file ----

    [Fact]
    public void The_prompt_file_has_every_command_and_loading_one_without_a_section_fails()
    {
        var real = FacilitatorPrompts.LoadFromBuildOutput();
        foreach (var key in FacilitatorPrompts.LeadCommands.Concat(FacilitatorPrompts.ReviewerFocuses).Append(FacilitatorPrompts.StayHighLevel))
            Assert.Contains($"command=\"{key}\"", real.Block(key));

        var path = Path.Combine(Path.GetTempPath(), $"facilitator-{Guid.NewGuid():N}.md");
        try
        {
            File.WriteAllText(path, "## clarify\nOnly this one.\n");
            var ex = Assert.Throws<InvalidOperationException>(() => FacilitatorPrompts.Load(path));
            Assert.Contains("real-example", ex.Message);
        }
        finally { File.Delete(path); }
    }
}

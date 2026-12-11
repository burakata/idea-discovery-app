using System.Net;
using System.Text.Json;
using IdeaDiscovery.Api.Lead;
using static IdeaDiscovery.Api.Tests.AiModesTestSupport;
using static IdeaDiscovery.Api.Tests.ConversationsTestSupport;
using static IdeaDiscovery.Api.Tests.LeadHelpers;
using static IdeaDiscovery.Api.Tests.LeadTestSupport;
using static IdeaDiscovery.Api.Tests.ProjectsTestSupport;
using static IdeaDiscovery.Api.Tests.SpecialistRunsTestSupport;
using static IdeaDiscovery.Api.Tests.SummaryTestSupport;

namespace IdeaDiscovery.Api.Tests;

// The Lead's private consult (PRD A09, decision D2): with the project's switch on and the
// conversation in Review, the Lead may ask one specialist once before it drafts. Burak sees what
// it asked; owners see nothing of it, and the marker can never be posted.
public class LeadConsultTests
{
    private const string Reason = "an owner's answer about weekly orders is vague";
    private const string Question = "Could you walk me through last week's orders?";
    private const string Finding = "ZQX-CONSULT-FINDING-7741";
    private const string Reviewer = "CONSULT clarity-reviewer: " + Reason;

    private static Task<HttpResponseMessage> SetSwitch(Person burak, Guid projectId, bool on) =>
        burak.Put($"/consultant/projects/{projectId}", new
        {
            titleEn = "Warehouse idea", titleTr = "Depo fikri", introEn = "An intro.", introTr = "Bir giris.",
            leadMayConsult = on,
        });

    private static async Task<Room> ConsultRoom(RoomsFactory f, bool on = true)
    {
        var r = await NewRoom(f, f);
        if (on) Assert.Equal(HttpStatusCode.OK, (await SetSwitch(r.Burak, r.ProjectId, true)).StatusCode);
        return r;
    }

    private static async Task<JsonElement> RawNewestDraft(Person burak, Guid projectId) =>
        (await burak.Json(await burak.Http.GetAsync(DraftsUrl(projectId)))).EnumerateArray().First();

    private static void Script(RoomsFactory f, params string[] answers)
    {
        foreach (var answer in answers) f.QueueAnswer(answer);
    }

    // ---- A09 ----

    [Fact]
    public async Task A09_the_lead_consults_the_reviewer_and_only_Burak_sees_it()
    {
        using var f = new RoomsFactory();
        var r = await ConsultRoom(f);
        var other = await r.Burak.CreateProject("Another idea");
        Script(f, Reviewer, ReviewerAnswer(Finding, 1), Question);

        await r.OwnerSays("We take orders by phone, maybe a lot.");
        var draft = await r.Burak.WaitForState(r.ProjectId, "ready");

        // The draft is the second answer; the second request carried the result and offered nothing more.
        Assert.Equal(Question, draft.Text);
        var calls = f.Fake().Calls;
        Assert.Equal(3, calls.Count);
        Assert.Contains("<consult_offer private=\"true\">", calls[0].Context);
        Assert.Equal(LeadRequestKind.ClarityReview, calls[1].Kind);
        Assert.Contains("<specialist_result private=\"true\"", calls[2].Context);
        Assert.Contains(Finding, calls[2].Context);
        Assert.DoesNotContain("<consult_offer", calls[2].Context);

        // Burak sees the run, asked by the Lead, and the draft links to it.
        var run = Assert.Single(await r.Burak.ReadRuns(r.ProjectId));
        Assert.Equal("lead", run.GetProperty("trigger").GetString());
        Assert.Equal("clarity_reviewer", run.GetProperty("role").GetString());
        Assert.Equal(Reason, run.GetProperty("purpose").GetString());
        Assert.Equal("done", run.GetProperty("state").GetString());
        var raw = await RawNewestDraft(r.Burak, r.ProjectId);
        Assert.Equal(run.GetProperty("id").GetGuid(), raw.GetProperty("consultRunId").GetGuid());
        Assert.Equal("clarity_reviewer", raw.GetProperty("consultRole").GetString());

        // Owners and other projects: nothing.
        foreach (var owner in new[] { r.Owner1, r.Owner2 })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await owner.Http.GetAsync(RunsUrl(r.ProjectId))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await owner.Http.GetAsync(DraftsUrl(r.ProjectId))).StatusCode);
            var summary = await owner.Http.GetStringAsync(SummaryUrl(r.ProjectId));
            Assert.DoesNotContain(Finding, summary);
            Assert.DoesNotContain("CONSULT", summary);
        }
        await r.AssertOwnersSeeNothingOf(Finding, "CONSULT", Reason);
        Assert.Empty(await r.Burak.ReadRuns(other));
    }

    // ---- not offered ----

    [Fact]
    public async Task With_the_switch_off_nothing_is_offered_and_a_marker_is_never_posted_or_run()
    {
        using var f = new RoomsFactory();
        var r = await ConsultRoom(f, on: false);
        Script(f, Reviewer);

        await r.OwnerSays("We take orders by phone.");
        var draft = await r.Burak.WaitForState(r.ProjectId, "failed");

        Assert.Equal("invalid_output", draft.FailureReason);
        Assert.DoesNotContain("consult_offer", Assert.Single(f.Fake().Calls).Context);
        Assert.Empty(await r.Burak.ReadRuns(r.ProjectId));
        Assert.Empty(await r.Burak.AssistantMessages(r));
    }

    [Fact]
    public async Task In_Automatic_mode_nothing_is_offered_and_a_marker_is_never_posted_or_run()
    {
        using var f = new RoomsFactory();
        var r = await ConsultRoom(f);
        await r.SetModeOk("automatic");
        Script(f, Reviewer);

        await r.OwnerSays("We take orders by phone.");
        await r.WaitForModelCalls(1);
        var draft = await r.Burak.WaitForState(r.ProjectId, "failed");

        Assert.Equal("invalid_output", draft.FailureReason);
        Assert.DoesNotContain("consult_offer", Assert.Single(f.Fake().Calls).Context);
        Assert.Empty(await r.Burak.ReadRuns(r.ProjectId));
        Assert.Empty(await r.Burak.AssistantMessages(r));
    }

    [Fact]
    public async Task In_Off_mode_the_lead_is_not_asked_at_all()
    {
        using var f = new RoomsFactory();
        var r = await ConsultRoom(f);
        await r.SetModeOk("off");

        await r.OwnerSays("We take orders by phone.");
        await Task.Delay(300);

        Assert.Empty(f.Fake().Calls);
        Assert.Empty(await r.Burak.ReadRuns(r.ProjectId));
        Assert.Empty(await r.Burak.Drafts(r.ProjectId));
    }

    [Fact]
    public async Task A_draft_made_in_Automatic_is_not_offered_the_consult_after_a_switch_to_Review()
    {
        using var f = new RoomsFactory();
        var r = await ConsultRoom(f); // Review, switch on
        f.WithDb(db =>
        {
            db.LeadDrafts.Add(new IdeaDiscovery.Api.Data.LeadDraft
            {
                Id = Guid.NewGuid(), ProjectId = r.ProjectId,
                ConversationId = db.Conversations.Single(c => c.ProjectId == r.ProjectId).Id,
                State = IdeaDiscovery.Api.Data.LeadDraftState.Queued, Trigger = IdeaDiscovery.Api.Data.LeadDraftTrigger.Consultant,
                Mode = IdeaDiscovery.Api.Data.AiMode.Automatic, CreatedAt = f.Now, UpdatedAt = f.Now,
            });
            db.SaveChanges();
            return 0;
        });
        Script(f, Reviewer);

        var draft = await r.Burak.WaitForState(r.ProjectId, "failed");

        Assert.Equal("invalid_output", draft.FailureReason);
        Assert.DoesNotContain("consult_offer", Assert.Single(f.Fake().Calls).Context);
        Assert.Empty(await r.Burak.ReadRuns(r.ProjectId));
    }

    [Fact]
    public void A_draft_with_a_consult_run_is_never_posted_automatically()
    {
        IdeaDiscovery.Api.Data.LeadDraft Draft(Guid? consult) => new()
        {
            Mode = IdeaDiscovery.Api.Data.AiMode.Automatic, Trigger = IdeaDiscovery.Api.Data.LeadDraftTrigger.OwnerMessage,
            ConsultRunId = consult,
        };
        Assert.True(LeadWorker.IsAutomaticEligible(Draft(null)));
        Assert.False(LeadWorker.IsAutomaticEligible(Draft(Guid.NewGuid())));
    }

    [Fact]
    public async Task A_redraft_may_consult_again_once()
    {
        using var f = new RoomsFactory();
        var r = await ConsultRoom(f);
        Script(f, Reviewer, ReviewerAnswer(Finding, 1), Question);
        await r.OwnerSays("We take orders by phone.");
        var first = await r.Burak.WaitForState(r.ProjectId, "ready");
        var firstRun = (await RawNewestDraft(r.Burak, r.ProjectId)).GetProperty("consultRunId").GetGuid();

        await r.OwnerSays("And also by email."); // the draft is now stale, so it can be redrafted
        Script(f, Reviewer, ReviewerAnswer(Finding, 1), Question);
        Assert.Equal(HttpStatusCode.Accepted, (await r.Burak.Post(RedraftUrl(r.ProjectId, first.Id))).StatusCode);
        var second = await r.Burak.WaitForState(r.ProjectId, "ready");

        Assert.NotEqual(first.Id, second.Id);
        var raw = await RawNewestDraft(r.Burak, r.ProjectId);
        Assert.NotEqual(firstRun, raw.GetProperty("consultRunId").GetGuid());
        Assert.Equal(2, (await r.Burak.ReadRuns(r.ProjectId)).Count); // one consult per draft
    }

    // ---- limits ----

    [Fact]
    public async Task A_second_marker_after_the_result_is_neither_run_nor_posted()
    {
        using var f = new RoomsFactory();
        var r = await ConsultRoom(f);
        Script(f, Reviewer, ReviewerAnswer(Finding, 1), "CONSULT domain-specialist: delivery rounds");

        await r.OwnerSays("We take orders by phone.");
        var draft = await r.Burak.WaitForState(r.ProjectId, "failed");

        Assert.Equal("invalid_output", draft.FailureReason);
        Assert.Equal(3, f.Fake().Calls.Count);
        Assert.Single(await r.Burak.ReadRuns(r.ProjectId));
        Assert.Empty(await r.Burak.AssistantMessages(r));
    }

    [Fact]
    public async Task When_the_cap_blocks_the_run_the_draft_is_still_written_without_it()
    {
        using var f = new RoomsFactory();
        using var host = f.WithWebHostBuilder(b => b.UseSetting("Ai:MaxDraftsPerProjectPerHour", "1"));
        var r = await NewRoom(host, f);
        Assert.Equal(HttpStatusCode.OK, (await SetSwitch(r.Burak, r.ProjectId, true)).StatusCode);
        r.FakeOf().Respond((_, _) => Task.FromResult(Reviewer));
        r.FakeOf().Respond((_, _) => Task.FromResult(Question));

        await r.OwnerSays("We take orders by phone.");
        var draft = await r.Burak.WaitForState(r.ProjectId, "ready");

        Assert.Equal(Question, draft.Text);
        var calls = r.FakeOf().Calls;
        Assert.Equal(2, calls.Count);
        Assert.DoesNotContain("specialist_result", calls[1].Context);
        Assert.DoesNotContain("consult_offer", calls[1].Context);
        Assert.Empty(await r.Burak.ReadRuns(r.ProjectId));
        Assert.Equal(JsonValueKind.Null, (await RawNewestDraft(r.Burak, r.ProjectId)).GetProperty("consultRunId").ValueKind);
    }

    // ---- approve ----

    [Fact]
    public async Task Approve_refuses_text_that_holds_the_marker()
    {
        using var f = new RoomsFactory();
        var r = await ConsultRoom(f);
        Script(f, Question);
        await r.OwnerSays("We take orders by phone.");
        var draft = await r.Burak.WaitForState(r.ProjectId, "ready");

        var edited = await r.Burak.Post(ApproveUrl(r.ProjectId, draft.Id), new { text = Reviewer });

        Assert.Equal(HttpStatusCode.BadRequest, edited.StatusCode);
        Assert.Empty(await r.Burak.AssistantMessages(r));
        Assert.Equal("ready", (await r.Burak.Drafts(r.ProjectId)).First().State);
    }

    // ---- the switch ----

    [Fact]
    public async Task Only_Burak_reads_or_sets_the_switch_and_a_change_is_audited()
    {
        using var f = new RoomsFactory();
        var r = await ConsultRoom(f, on: false);
        Assert.False((await r.Burak.ProjectJson(r.ProjectId)).GetProperty("leadMayConsult").GetBoolean());

        Assert.Equal(HttpStatusCode.OK, (await SetSwitch(r.Burak, r.ProjectId, true)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SetSwitch(r.Burak, r.ProjectId, true)).StatusCode); // no change
        Assert.True((await r.Burak.ProjectJson(r.ProjectId)).GetProperty("leadMayConsult").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await SetSwitch(r.Burak, r.ProjectId, false)).StatusCode);

        var audits = f.WithDb(db => db.AuditEvents
            .Where(a => a.ProjectId == r.ProjectId && a.Action == "lead_consult_changed")
            .OrderBy(a => a.CreatedAt).Select(a => a.Details).ToList());
        Assert.Equal(2, audits.Count);
        Assert.Contains("on", audits[0]);
        Assert.Contains("off", audits[1]);

        Assert.False((await r.Owner1.ProjectJson(r.ProjectId)).TryGetProperty("leadMayConsult", out _));
        Assert.Equal(HttpStatusCode.Forbidden, (await SetSwitch(r.Owner1, r.ProjectId, true)).StatusCode);
        Assert.False((await r.Burak.ProjectJson(r.ProjectId)).GetProperty("leadMayConsult").GetBoolean());
    }
}

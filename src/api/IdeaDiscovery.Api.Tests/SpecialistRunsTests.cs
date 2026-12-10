using System.Net;
using System.Text.Json;
using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Lead;
using Microsoft.Extensions.DependencyInjection;
using static IdeaDiscovery.Api.Tests.AiModesTestSupport;
using static IdeaDiscovery.Api.Tests.ConversationsTestSupport;
using static IdeaDiscovery.Api.Tests.LeadHelpers;
using static IdeaDiscovery.Api.Tests.LeadTestSupport;
using static IdeaDiscovery.Api.Tests.SpecialistRunsTestSupport;
using static IdeaDiscovery.Api.Tests.SummaryProposalsTestSupport;

namespace IdeaDiscovery.Api.Tests;

// The rest of the specialists' runs (PR 2): refusals, caps, staleness, audit, failures, requeue
// and what the model is shown. Step 1's privacy tests cover access and the happy paths.
public class SpecialistRunsTests
{
    private const string Reviewer = "clarity_reviewer";
    private const string Domain = "domain_specialist";

    private static async Task<ProposalRoom> OffRoom(RoomsFactory f)
    {
        var r = await NewProposalRoom(f);
        await r.SetMode("off");
        return r;
    }

    private static async Task<JsonElement> RunAndWait(Person burak, Guid projectId, string role, string? topic = null)
    {
        var queued = await burak.RequestOk(projectId, role, topic);
        return await burak.WaitForAgentRun(projectId, queued.GetProperty("id").GetGuid());
    }

    // ---- 409s ----

    [Fact]
    public async Task A_second_open_run_of_the_same_role_is_refused_but_the_other_role_is_allowed()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        await r.Says(r.Owner1, "Orders reach us by phone.");
        var gate = new Gate();
        f.Fake().Respond(async (_, ct) => await gate.Answer.WaitAsync(ct));

        var first = await r.Burak.RequestOk(r.ProjectId, Reviewer);
        var again = await r.Burak.RequestRun(r.ProjectId, Reviewer);
        var other = await r.Burak.RequestOk(r.ProjectId, Domain, "phone orders");

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("run_in_progress", await r.Burak.ErrorCode(again));
        gate.Release(ReviewerAnswer("Done."));
        await r.Burak.WaitForAgentRun(r.ProjectId, first.GetProperty("id").GetGuid());
        await r.Burak.WaitForAgentRun(r.ProjectId, other.GetProperty("id").GetGuid());
        // Once it has finished, the role can be asked again.
        Assert.Equal("done", (await RunAndWait(r.Burak, r.ProjectId, Reviewer)).GetProperty("state").GetString());
    }

    [Fact]
    public async Task A_project_without_a_conversation_gives_no_conversation()
    {
        using var f = new RoomsFactory();
        var burak = await f.ConsultantSignedIn();
        var projectId = f.SeedProject("No conversation yet");

        var response = await burak.RequestRun(projectId, Reviewer);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("no_conversation", await burak.ErrorCode(response));
    }

    [Fact]
    public async Task Without_a_provider_a_run_is_refused_with_lead_unavailable()
    {
        using var f = new RoomsFactory();
        using var host = f.WithWebHostBuilder(b => b.UseSetting("Ai:Provider", ""));
        var r = await NewRoom(host, f);

        var response = await r.Burak.RequestRun(r.ProjectId, Reviewer);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("lead_unavailable", await r.Burak.ErrorCode(response));
        Assert.Empty(await r.Burak.ReadRuns(r.ProjectId));
    }

    [Fact]
    public async Task A_run_on_a_finished_conversation_reads_that_conversation()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        var said = await r.Says(r.Owner1, "Orders reach us by phone.");
        Assert.True((await r.Burak.Post(FinishUrl(r.ProjectId))).IsSuccessStatusCode);
        f.QueueAnswer(ReviewerAnswer("Finding.", said));

        var run = await RunAndWait(r.Burak, r.ProjectId, Reviewer);

        Assert.Equal("done", run.GetProperty("state").GetString());
        Assert.Equal(r.Number, run.GetProperty("conversation").GetInt32());
    }

    // ---- caps ----

    [Fact]
    public async Task Specialist_runs_count_with_drafts_and_summary_runs_in_the_hourly_cap()
    {
        using var f = new RoomsFactory();
        using var host = f.WithWebHostBuilder(b => b.UseSetting("Ai:MaxDraftsPerProjectPerHour", "2"));
        var r = await NewRoom(host, f);
        await r.OwnerSays("Orders reach us by phone."); // review mode: one draft
        await r.Burak.WaitForDraft(r.ProjectId);
        var ask = await r.Burak.Ask(r.ProjectId); // one summary run
        Assert.Equal(HttpStatusCode.Accepted, ask.StatusCode);
        await r.Burak.WaitForRun(r.ProjectId);
        var calls = r.FakeOf().Calls.Count;

        var queued = await r.Burak.RequestOk(r.ProjectId, Reviewer);

        Assert.Equal("failed", queued.GetProperty("state").GetString());
        Assert.Equal("cap_reached", queued.GetProperty("failureReason").GetString());
        await Task.Delay(300);
        Assert.Equal(calls, r.FakeOf().Calls.Count);
    }

    [Fact]
    public async Task A_specialist_run_counts_against_the_leads_drafts()
    {
        using var f = new RoomsFactory();
        using var host = f.WithWebHostBuilder(b => b.UseSetting("Ai:MaxDraftsPerProjectPerHour", "1"));
        var r = await NewRoom(host, f);
        await r.SetModeOk("off");
        Assert.Equal("done", (await RunAndWait(r.Burak, r.ProjectId, Reviewer)).GetProperty("state").GetString());
        await r.SetModeOk("review");

        await r.OwnerSays("Orders reach us by phone.");
        var draft = await r.Burak.WaitForDraft(r.ProjectId);

        Assert.Equal("failed", draft.State);
        Assert.Equal("cap_reached", draft.FailureReason);
    }

    [Fact]
    public async Task A_run_refused_for_the_cap_does_not_count_and_old_runs_leave_the_hour()
    {
        using var f = new RoomsFactory();
        using var host = f.WithWebHostBuilder(b => b.UseSetting("Ai:MaxDraftsPerProjectPerHour", "2"));
        var r = await NewRoom(host, f);
        await r.SetModeOk("off");
        await RunAndWait(r.Burak, r.ProjectId, Reviewer);
        f.Clock.Advance(TimeSpan.FromMinutes(30));
        await RunAndWait(r.Burak, r.ProjectId, Domain, "phone orders");
        var capped = await r.Burak.RequestOk(r.ProjectId, Reviewer);
        Assert.Equal("cap_reached", capped.GetProperty("failureReason").GetString());

        // The first run is now over an hour old; the capped one must not take its place.
        f.Clock.Advance(TimeSpan.FromMinutes(31));
        var next = await r.Burak.RequestOk(r.ProjectId, Reviewer);

        Assert.Equal("queued", next.GetProperty("state").GetString());
    }

    // ---- stale, audit, context facts ----

    [Fact]
    public async Task A_run_is_stale_once_a_person_writes_after_it_read_and_carries_what_it_read()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        var said = await r.Says(r.Owner1, "Orders reach us by phone.");
        f.QueueAnswer(ReviewerAnswer("Finding.", said));
        var run = await RunAndWait(r.Burak, r.ProjectId, Reviewer);
        f.QueueAnswer(SpecialistAnswer("Explanation.", "Question?"));
        var domain = await RunAndWait(r.Burak, r.ProjectId, Domain, "phone orders");

        Assert.False(run.GetProperty("stale").GetBoolean());
        var context = run.GetProperty("context");
        Assert.Equal(said, context.GetProperty("firstMessage").GetInt32());
        Assert.Equal(said, context.GetProperty("lastMessage").GetInt32());
        Assert.Equal(0, context.GetProperty("leftOut").GetInt32());
        Assert.True(context.GetProperty("summaryIncluded").GetBoolean());
        Assert.False(domain.GetProperty("context").GetProperty("summaryIncluded").GetBoolean());

        await r.Says(r.Owner2, "We also take orders by email.");
        var runs = await r.Burak.ReadRuns(r.ProjectId);
        Assert.All(runs, x => Assert.True(x.GetProperty("stale").GetBoolean()));
    }

    [Fact]
    public async Task Asking_is_audited_without_the_topic()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        await r.Says(r.Owner1, "Orders reach us by phone.");
        var run = await RunAndWait(r.Burak, r.ProjectId, Domain, "SECRET-TOPIC-7731");
        var id = run.GetProperty("id").GetGuid();

        var details = f.WithDb(db => db.AuditEvents.Where(a => a.Action == "agent_run_requested").Select(a => a.Details).Single());

        Assert.NotNull(details);
        Assert.Contains($"run:{id}", details);
        Assert.Contains("role:domain_specialist", details);
        Assert.Contains("conversation:", details);
        Assert.DoesNotContain("SECRET-TOPIC-7731", details);
    }

    // ---- failures ----

    [Theory]
    [InlineData("this is not json")]
    [InlineData("[]")]
    [InlineData("{\"finding\":\"x\"}")]
    public async Task An_answer_in_the_wrong_shape_fails_the_run_as_invalid_output(string answer)
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        await r.Says(r.Owner1, "Orders reach us by phone.");
        f.QueueAnswer(answer);

        var run = await RunAndWait(r.Burak, r.ProjectId, Reviewer);

        Assert.Equal("failed", run.GetProperty("state").GetString());
        Assert.Equal("invalid_output", run.GetProperty("failureReason").GetString());
        Assert.Equal(JsonValueKind.Null, run.GetProperty("result").ValueKind);
        Assert.Empty(run.GetProperty("sources").EnumerateArray());
    }

    [Fact]
    public async Task A_model_that_throws_fails_the_run_as_error_without_provider_text()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        await r.Says(r.Owner1, "Orders reach us by phone.");
        f.Fake().Respond((_, _) => throw new InvalidOperationException("provider said PROVIDER-TEXT"));

        var run = await RunAndWait(r.Burak, r.ProjectId, Domain, "phone orders");

        Assert.Equal("failed", run.GetProperty("state").GetString());
        Assert.Equal("error", run.GetProperty("failureReason").GetString());
        Assert.DoesNotContain("PROVIDER-TEXT", run.GetRawText());
    }

    [Fact]
    public async Task A_fenced_answer_is_accepted()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        await r.Says(r.Owner1, "Orders reach us by phone.");
        f.QueueAnswer(Fenced(SpecialistAnswer("Plain words.", "Is this close?")));

        var run = await RunAndWait(r.Burak, r.ProjectId, Domain, "phone orders");

        Assert.Equal("done", run.GetProperty("state").GetString());
    }

    // ---- restart ----

    [Fact]
    public async Task A_run_left_drafting_by_a_restart_is_queued_again_and_finished()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        await r.Says(r.Owner1, "Orders reach us by phone.");
        var id = Guid.CreateVersion7();
        var conversationId = f.WithDb(db => db.Conversations.Single(c => c.ProjectId == r.ProjectId).Id);
        f.WithDb(db =>
        {
            db.AgentRuns.Add(new AgentRun
            {
                Id = id, ProjectId = r.ProjectId, ConversationId = conversationId, Role = AgentRole.ClarityReviewer,
                Trigger = AgentRunTrigger.Consultant, State = AgentRunState.Drafting, Attempts = 1, PromptVersion = "old",
                CreatedAt = f.Now, UpdatedAt = f.Now,
            });
            db.SaveChanges();
            return 0;
        });

        // A second app on the same database starts its worker, as after a restart.
        using var restarted = f.WithWebHostBuilder(_ => { });
        _ = restarted.CreateClient();
        await WaitUntil(
            () => f.WithDb(db => db.AgentRuns.Single(x => x.Id == id).State) == AgentRunState.Done, "the interrupted run to finish");
    }

    // ---- what the model is shown ----

    [Fact]
    public async Task The_model_is_shown_this_discussion_and_each_role_its_own_blocks()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        await r.Says(r.Owner1, "Orders reach us by phone.");
        var other = await r.Burak.CreateProject("Another idea");
        await r.Burak.PostMessage(other, "OTHER-PROJECT-MARKER");
        var before = f.Fake().Calls.Count;

        await RunAndWait(r.Burak, r.ProjectId, Reviewer);
        await RunAndWait(r.Burak, r.ProjectId, Domain, "a <b> & c");

        var calls = f.Fake().Calls.Skip(before).ToList();
        var review = Assert.Single(calls, c => c.Kind == LeadRequestKind.ClarityReview);
        var specialist = Assert.Single(calls, c => c.Kind == LeadRequestKind.DomainSpecialist);
        Assert.Contains("<summary>", review.Context);
        Assert.Contains("Orders reach us by phone.", review.Context);
        Assert.DoesNotContain("<topic>", review.Context);
        Assert.DoesNotContain("<summary>", specialist.Context);
        Assert.Contains("<topic>a &lt;b&gt; &amp; c</topic>", specialist.Context);
        Assert.All(calls, c => Assert.DoesNotContain("OTHER-PROJECT-MARKER", c.Context));
    }

    // ---- the Lead's contexts never carry a run (step 1's version of this cannot reach its second draft) ----

    [Fact]
    public async Task After_a_run_the_leads_next_draft_and_summary_suggestions_carry_none_of_it()
    {
        const string marker = "ZQX-RUN-MARKER-5512";
        using var f = new RoomsFactory();
        var r = await NewProposalRoom(f);
        var said = await r.Says(r.Owner1, "Orders reach us by phone.");
        var first = await r.Burak.WaitForDraft(r.ProjectId);
        Assert.Equal(HttpStatusCode.NoContent, (await r.Burak.Post(RejectUrl(r.ProjectId, first.Id))).StatusCode);
        f.QueueAnswer(ReviewerAnswer($"Finding {marker}", said));
        await RunAndWait(r.Burak, r.ProjectId, Reviewer);
        var before = f.Fake().Calls.Count;

        await r.Says(r.Owner2, "We also take orders by email.");
        await r.Burak.WaitForDraft(r.ProjectId, first.Id);
        await r.Burak.Ask(r.ProjectId);
        await r.Burak.WaitForRun(r.ProjectId);

        var later = f.Fake().Calls.Skip(before).ToList();
        Assert.True(later.Count >= 2);
        Assert.All(later, c => Assert.DoesNotContain(marker, c.Context));
    }
}

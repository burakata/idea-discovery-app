using System.Net;
using System.Text.Json;
using static IdeaDiscovery.Api.Tests.ConversationsTestSupport;
using static IdeaDiscovery.Api.Tests.LeadHelpers;
using static IdeaDiscovery.Api.Tests.LeadTestSupport;
using static IdeaDiscovery.Api.Tests.SpecialistRunsTestSupport;
using static IdeaDiscovery.Api.Tests.SummaryProposalsTestSupport;

namespace IdeaDiscovery.Api.Tests;

// Track A PR 2: the specialists' runs (Clarity Reviewer, Domain Specialist) are Burak's only.
// Written against the contract before the feature exists.
public class SpecialistRunsPrivacyTests
{
    private const string Marker = "ZQX-SPECIALIST-TEXT-8841";
    private const string Reviewer = "clarity_reviewer";
    private const string Domain = "domain_specialist";

    private static async Task<ProposalRoom> OffRoom(RoomsFactory f)
    {
        var r = await NewProposalRoom(f);
        await r.SetMode("off");
        return r;
    }

    // ---- happy paths ----

    [Fact]
    public async Task The_reviewer_finishes_and_its_cited_message_comes_back_as_a_source()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        var said = await r.Says(r.Owner1, "Orders reach us by phone.");
        f.QueueAnswer(ReviewerAnswer("The owners agree on phone orders.", said));

        var queued = await r.Burak.RequestOk(r.ProjectId, Reviewer);
        var run = await r.Burak.WaitForAgentRun(r.ProjectId, queued.GetProperty("id").GetGuid());

        Assert.Equal("done", run.GetProperty("state").GetString());
        Assert.Equal(Reviewer, run.GetProperty("role").GetString());
        Assert.Equal("consultant", run.GetProperty("trigger").GetString());
        Assert.Equal(JsonValueKind.Null, run.GetProperty("purpose").ValueKind);
        Assert.Equal("The owners agree on phone orders.", run.GetProperty("result").GetProperty("finding").GetString());
        var source = Assert.Single(run.GetProperty("sources").EnumerateArray());
        Assert.Equal(said, source.GetProperty("number").GetInt32());
        Assert.Equal("Orders reach us by phone.", source.GetProperty("text").GetString());
    }

    [Fact]
    public async Task A_cited_message_number_that_does_not_exist_is_dropped()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        var said = await r.Says(r.Owner1, "Orders reach us by phone.");
        f.QueueAnswer(ReviewerAnswer("The owners agree on phone orders.", said, 99));

        var queued = await r.Burak.RequestOk(r.ProjectId, Reviewer);
        var run = await r.Burak.WaitForAgentRun(r.ProjectId, queued.GetProperty("id").GetGuid());

        Assert.Equal("done", run.GetProperty("state").GetString());
        var numbers = run.GetProperty("sources").EnumerateArray().Select(s => s.GetProperty("number").GetInt32()).ToList();
        Assert.Equal([said], numbers);
        Assert.DoesNotContain(99, run.GetProperty("result").GetProperty("evidence").EnumerateArray()
            .Select(e => e.GetProperty("message").GetInt32()));
    }

    [Fact]
    public async Task The_domain_specialist_finishes_with_its_topic_and_result()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        await r.Says(r.Owner1, "We ship pallets to shops.");
        f.QueueAnswer(SpecialistAnswer("Pallets are flat bases for goods.", "How many pallets go out a week?"));

        var queued = await r.Burak.RequestOk(r.ProjectId, Domain, "  pallet shipping  ");
        var run = await r.Burak.WaitForAgentRun(r.ProjectId, queued.GetProperty("id").GetGuid());

        Assert.Equal("done", run.GetProperty("state").GetString());
        Assert.Equal(Domain, run.GetProperty("role").GetString());
        Assert.Equal("pallet shipping", run.GetProperty("purpose").GetString());
        var result = run.GetProperty("result");
        Assert.Equal("Pallets are flat bases for goods.", result.GetProperty("explanation").GetString());
        Assert.Equal("How many pallets go out a week?", result.GetProperty("question").GetString());
        Assert.Equal("en", result.GetProperty("language").GetString());
    }

    [Fact]
    public async Task A_run_is_allowed_in_off_mode_and_is_listed_newest_first()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        await r.Says(r.Owner1, "We ship pallets to shops.");
        f.QueueAnswer(SpecialistAnswer("First.", "Q1?"));
        var first = await r.Burak.RequestOk(r.ProjectId, Domain, "pallets");
        await r.Burak.WaitForAgentRun(r.ProjectId, first.GetProperty("id").GetGuid());
        f.QueueAnswer(ReviewerAnswer("Second."));
        var second = await r.Burak.RequestOk(r.ProjectId, Reviewer);
        await r.Burak.WaitForAgentRun(r.ProjectId, second.GetProperty("id").GetGuid());

        var runs = await r.Burak.ReadRuns(r.ProjectId);

        Assert.Equal(
            [second.GetProperty("id").GetGuid(), first.GetProperty("id").GetGuid()],
            runs.Select(x => x.GetProperty("id").GetGuid()).ToArray());
    }

    // ---- request validation ----

    [Fact]
    public async Task The_topic_is_required_for_the_domain_specialist_and_refused_for_the_reviewer()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        await r.Says(r.Owner1, "We ship pallets to shops.");
        var calls = f.Fake().Calls.Count;

        foreach (var response in new[]
        {
            await r.Burak.RequestRun(r.ProjectId, Domain),
            await r.Burak.RequestRun(r.ProjectId, Domain, "   "),
            await r.Burak.RequestRun(r.ProjectId, Domain, new string('x', 501)),
            await r.Burak.RequestRun(r.ProjectId, Reviewer, "a topic"),
            await r.Burak.RequestRun(r.ProjectId, "lead"),
        })
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("invalid", await r.Burak.ErrorCode(response));
        }

        Assert.Empty(await r.Burak.ReadRuns(r.ProjectId));
        Assert.Equal(calls, f.Fake().Calls.Count);
    }

    // ---- privacy: owners never see a run ----

    [Fact]
    public async Task No_owner_read_carries_a_runs_text()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        var said = await r.Says(r.Owner1, "Orders reach us by phone.");
        f.QueueAnswer(ReviewerAnswer($"Finding {Marker}", said));
        var reviewer = await r.Burak.RequestOk(r.ProjectId, Reviewer);
        await r.Burak.WaitForAgentRun(r.ProjectId, reviewer.GetProperty("id").GetGuid());
        f.QueueAnswer(SpecialistAnswer($"Explanation {Marker}", $"Question {Marker}?"));
        var domain = await r.Burak.RequestOk(r.ProjectId, Domain, $"Topic {Marker}");
        await r.Burak.WaitForAgentRun(r.ProjectId, domain.GetProperty("id").GetGuid());

        foreach (var owner in new[] { r.Owner1, r.Owner2 })
        {
            Assert.DoesNotContain(Marker, await r.OwnerEverything(owner));
        }
        Assert.Contains(Marker, (await r.Burak.Http.GetStringAsync(RunsUrl(r.ProjectId))));
    }

    [Fact]
    public async Task The_leads_chat_draft_context_and_the_summary_suggestions_context_never_include_a_run()
    {
        using var f = new RoomsFactory();
        var r = await NewProposalRoom(f);
        var said = await r.Says(r.Owner1, "Orders reach us by phone.");
        var firstDraft = await r.Burak.WaitForDraft(r.ProjectId);
        // A ready draft stays open and blocks the next one: Burak rejects it first.
        Assert.Equal(HttpStatusCode.NoContent, (await r.Burak.Post(RejectUrl(r.ProjectId, firstDraft.Id))).StatusCode);
        f.QueueAnswer(ReviewerAnswer($"Finding {Marker}", said));
        var run = await r.Burak.RequestOk(r.ProjectId, Reviewer);
        await r.Burak.WaitForAgentRun(r.ProjectId, run.GetProperty("id").GetGuid());
        var before = f.Fake().Calls.Count;

        await r.Says(r.Owner2, "We also take orders by email.");
        await r.Burak.WaitForDraft(r.ProjectId, firstDraft.Id);
        var ask = await r.Burak.Ask(r.ProjectId);
        Assert.Equal(HttpStatusCode.Accepted, ask.StatusCode);
        await r.Burak.WaitForRun(r.ProjectId);

        var later = f.Fake().Calls.Skip(before).ToList();
        Assert.NotEmpty(later);
        Assert.All(later, c =>
        {
            Assert.DoesNotContain(Marker, c.Context);
            Assert.DoesNotContain(Marker, c.SystemPrompt);
        });
    }

    [Fact]
    public async Task Mentioning_a_specialist_in_a_message_creates_no_run()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        var calls = f.Fake().Calls.Count;

        await r.Says(r.Owner1, "@Clarity Reviewer please check this.");
        await r.Says(r.Burak, "@Domain Specialist what is a pallet?");
        await Task.Delay(300);

        Assert.Empty(await r.Burak.ReadRuns(r.ProjectId));
        Assert.Equal(calls, f.Fake().Calls.Count);
    }

    // ---- access ----

    [Fact]
    public async Task Owners_are_refused_on_both_routes_and_no_model_is_called()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        await r.Says(r.Owner1, "Orders reach us by phone.");
        var calls = f.Fake().Calls.Count;

        foreach (var owner in new[] { r.Owner1, r.Owner2 })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await owner.RequestRun(r.ProjectId, Reviewer)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await owner.Http.GetAsync(RunsUrl(r.ProjectId))).StatusCode);
        }

        Assert.Equal(calls, f.Fake().Calls.Count);
        Assert.Empty(await r.Burak.ReadRuns(r.ProjectId));
    }

    [Fact]
    public async Task A_signed_out_caller_is_refused_on_both_routes()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        var stranger = f.NewPerson();

        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.RequestRun(r.ProjectId, Reviewer)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.Http.GetAsync(RunsUrl(r.ProjectId))).StatusCode);
    }

    [Fact]
    public async Task A_project_that_does_not_exist_is_not_found_on_both_routes()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        var missing = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.NotFound, (await r.Burak.RequestRun(missing, Reviewer)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await r.Burak.Http.GetAsync(RunsUrl(missing))).StatusCode);
    }

    [Fact]
    public async Task Another_projects_runs_are_not_listed()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        var said = await r.Says(r.Owner1, "Orders reach us by phone.");
        f.QueueAnswer(ReviewerAnswer("Finding.", said));
        var run = await r.Burak.RequestOk(r.ProjectId, Reviewer);
        await r.Burak.WaitForAgentRun(r.ProjectId, run.GetProperty("id").GetGuid());
        var other = await r.Burak.CreateProject("Another idea");

        Assert.Empty(await r.Burak.ReadRuns(other));
        Assert.Single(await r.Burak.ReadRuns(r.ProjectId));
    }
}

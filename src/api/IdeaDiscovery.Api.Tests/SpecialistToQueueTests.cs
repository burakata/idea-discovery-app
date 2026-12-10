using System.Net;
using System.Text.Json;
using static IdeaDiscovery.Api.Tests.AiModesTestSupport;
using static IdeaDiscovery.Api.Tests.ConversationsTestSupport;
using static IdeaDiscovery.Api.Tests.LeadTestSupport;
using static IdeaDiscovery.Api.Tests.SpecialistRunsTestSupport;
using static IdeaDiscovery.Api.Tests.SummaryProposalsTestSupport;

namespace IdeaDiscovery.Api.Tests;

// "Send to my queue" (PR 3): a finished specialist run's owner-facing text becomes an ordinary
// Lead draft that waits for Burak. Every refusal, and that owners see nothing before approval.
public class SpecialistToQueueTests
{
    private const string Reviewer = "clarity_reviewer";
    private const string Domain = "domain_specialist";
    private const string Marker = "ZQX-suggested-question";

    private static string ToQueueUrl(Guid projectId, Guid runId) =>
        $"/consultant/projects/{projectId}/agent-runs/{runId}/to-queue";

    private static string QuestionAnswer(int evidence, string kind = "question", string? text = Marker) =>
        JsonSerializer.Serialize(new
        {
            finding = "Two owners describe the order flow differently.",
            evidence = new[] { new { message = evidence, point = "This line shows it." } },
            ambiguity = (object?)null,
            interviewerIssue = (string?)null,
            nextAction = new { kind, text, language = text is null ? null : "en", when = "now" },
            why = "Because it is unclear.",
            caution = (string?)null,
        });

    // While the AI is Off the owner's message makes no Lead draft, so the queue starts empty.
    private static async Task<int> OwnerSaysWhileOff(ProposalRoom r)
    {
        await r.SetMode("off");
        return await r.Says(r.Owner1, "Orders reach us by phone.");
    }

    private static async Task<(ProposalRoom Room, Guid RunId)> FinishedReviewer(
        RoomsFactory f, string? kind = null, string? text = Marker, string mode = "review")
    {
        var r = await NewProposalRoom(f);
        var said = await OwnerSaysWhileOff(r);
        f.QueueAnswer(kind is null ? QuestionAnswer(said) : QuestionAnswer(said, kind, text));
        var queued = await r.Burak.RequestOk(r.ProjectId, Reviewer);
        var run = await r.Burak.WaitForAgentRun(r.ProjectId, queued.GetProperty("id").GetGuid());
        Assert.Equal("done", run.GetProperty("state").GetString());
        if (mode != "off") await r.SetMode(mode);
        return (r, run.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task A_suggested_question_becomes_a_ready_draft_and_approving_it_posts_the_assistants_message()
    {
        using var f = new RoomsFactory();
        var (r, runId) = await FinishedReviewer(f);

        var response = await r.Burak.Post(ToQueueUrl(r.ProjectId, runId));
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        var draft = Assert.Single(await r.Burak.Drafts(r.ProjectId));
        Assert.Equal("ready", draft.State);
        Assert.Equal("specialist", draft.Trigger);
        Assert.Equal(Marker, draft.Text);
        Assert.Equal(Marker, draft.OriginalText);
        Assert.Equal("en", draft.Language);

        // Owners read nothing of it before approval.
        foreach (var owner in new[] { r.Owner1, r.Owner2 })
            Assert.DoesNotContain(Marker, await r.OwnerEverything(owner));

        var approve = await r.Burak.Post(ApproveUrl(r.ProjectId, draft.Id), new { });
        Assert.Equal(HttpStatusCode.Created, approve.StatusCode);
        foreach (var owner in new[] { r.Owner1, r.Owner2 })
        {
            var assistant = Assert.Single((await owner.ReadAny(r.ProjectId, r.Number)).Where(m => m.AuthorKind == "assistant"));
            Assert.Equal(Marker, assistant.Text);
        }
    }

    [Fact]
    public async Task A_domain_specialists_explanation_then_question_is_the_draft_text()
    {
        using var f = new RoomsFactory();
        var r = await NewProposalRoom(f);
        await OwnerSaysWhileOff(r);
        f.QueueAnswer(SpecialistAnswer("Many shops take orders this way.", "How do orders reach you today?"));
        var queued = await r.Burak.RequestOk(r.ProjectId, Domain, "phone orders");
        await r.Burak.WaitForAgentRun(r.ProjectId, queued.GetProperty("id").GetGuid());
        await r.SetMode("review");

        Assert.Equal(HttpStatusCode.Accepted,
            (await r.Burak.Post(ToQueueUrl(r.ProjectId, queued.GetProperty("id").GetGuid()))).StatusCode);

        var draft = Assert.Single(await r.Burak.Drafts(r.ProjectId));
        Assert.Equal("Many shops take orders this way.\n\nHow do orders reach you today?", draft.Text);
    }

    [Fact]
    public async Task Automatic_mode_still_waits_for_burak()
    {
        using var f = new RoomsFactory();
        var (r, runId) = await FinishedReviewer(f, mode: "automatic");

        Assert.Equal(HttpStatusCode.Accepted, (await r.Burak.Post(ToQueueUrl(r.ProjectId, runId))).StatusCode);

        var draft = Assert.Single(await r.Burak.Drafts(r.ProjectId));
        Assert.Equal("ready", draft.State);
        Assert.Empty((await r.Owner1.ReadAny(r.ProjectId, r.Number)).Where(m => m.AuthorKind == "assistant"));
    }

    [Fact]
    public async Task Off_refuses_with_ai_off()
    {
        using var f = new RoomsFactory();
        var (r, runId) = await FinishedReviewer(f, mode: "off");

        var response = await r.Burak.Post(ToQueueUrl(r.ProjectId, runId));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("ai_off", await r.Burak.ErrorCode(response));
        Assert.Empty(await r.Burak.Drafts(r.ProjectId));
    }

    [Fact]
    public async Task A_finished_conversation_refuses_with_not_active()
    {
        using var f = new RoomsFactory();
        var (r, runId) = await FinishedReviewer(f);
        Assert.Equal(HttpStatusCode.NoContent, (await r.Burak.Post(FinishUrl(r.ProjectId))).StatusCode);

        var response = await r.Burak.Post(ToQueueUrl(r.ProjectId, runId));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("not_active", await r.Burak.ErrorCode(response));
    }

    [Fact]
    public async Task An_open_draft_refuses_with_draft_open_and_sending_twice_makes_one_draft()
    {
        using var f = new RoomsFactory();
        var (r, runId) = await FinishedReviewer(f);
        Assert.Equal(HttpStatusCode.Accepted, (await r.Burak.Post(ToQueueUrl(r.ProjectId, runId))).StatusCode);

        var again = await r.Burak.Post(ToQueueUrl(r.ProjectId, runId));

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("draft_open", await r.Burak.ErrorCode(again));
        Assert.Single(await r.Burak.Drafts(r.ProjectId));
    }

    [Fact]
    public async Task A_redraft_of_a_specialists_draft_is_an_ordinary_lead_redraft()
    {
        using var f = new RoomsFactory();
        var (r, runId) = await FinishedReviewer(f);
        Assert.Equal(HttpStatusCode.Accepted, (await r.Burak.Post(ToQueueUrl(r.ProjectId, runId))).StatusCode);
        // A new message makes the draft stale, so it can be redrafted.
        await r.Says(r.Owner2, "We also take orders by email.");
        var first = Assert.Single(await r.Burak.Drafts(r.ProjectId), d => d.Trigger == "specialist");
        Assert.True(first.Stale);

        var response = await r.Burak.Post(RedraftUrl(r.ProjectId, first.Id));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var next = await r.Burak.WaitForDraft(r.ProjectId, first.Id);
        Assert.Equal("consultant", next.Trigger);
        Assert.NotEqual(Marker, next.Text);
    }

    [Theory]
    [InlineData("none", null)]
    [InlineData("none", "Some text the model left behind.")]
    public async Task A_result_without_owner_facing_text_refuses_with_nothing_to_send(string kind, string? text)
    {
        using var f = new RoomsFactory();
        var r = await NewProposalRoom(f);
        var said = await OwnerSaysWhileOff(r);
        f.QueueAnswer(QuestionAnswer(said, kind, text));
        var queued = await r.Burak.RequestOk(r.ProjectId, Reviewer);
        var run = await r.Burak.WaitForAgentRun(r.ProjectId, queued.GetProperty("id").GetGuid());
        await r.SetMode("review");
        var runId = run.GetProperty("id").GetGuid();

        var response = await r.Burak.Post(ToQueueUrl(r.ProjectId, runId));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("nothing_to_send", await r.Burak.ErrorCode(response));
        Assert.Empty(await r.Burak.Drafts(r.ProjectId));
    }

    [Fact]
    public async Task A_run_that_has_not_finished_has_nothing_to_send()
    {
        using var f = new RoomsFactory();
        var r = await NewProposalRoom(f);
        await OwnerSaysWhileOff(r);
        await r.SetMode("review");
        var gate = new Gate();
        f.Fake().Respond(async (_, ct) => await gate.Answer.WaitAsync(ct));
        var queued = await r.Burak.RequestOk(r.ProjectId, Reviewer);

        var response = await r.Burak.Post(ToQueueUrl(r.ProjectId, queued.GetProperty("id").GetGuid()));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("nothing_to_send", await r.Burak.ErrorCode(response));
        gate.Release(ReviewerAnswer("Done."));
    }

    [Fact]
    public async Task Another_projects_run_and_an_unknown_run_are_not_found()
    {
        using var f = new RoomsFactory();
        var (r, runId) = await FinishedReviewer(f);
        var otherProject = await r.Burak.CreateProject();

        Assert.Equal(HttpStatusCode.NotFound, (await r.Burak.Post(ToQueueUrl(otherProject, runId))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await r.Burak.Post(ToQueueUrl(r.ProjectId, Guid.NewGuid()))).StatusCode);
        Assert.Empty(await r.Burak.Drafts(r.ProjectId));
    }

    [Fact]
    public async Task Owners_and_signed_out_callers_are_refused()
    {
        using var f = new RoomsFactory();
        var (r, runId) = await FinishedReviewer(f);

        foreach (var owner in new[] { r.Owner1, r.Owner2 })
            Assert.Equal(HttpStatusCode.Forbidden, (await owner.Post(ToQueueUrl(r.ProjectId, runId))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await f.NewPerson().Post(ToQueueUrl(r.ProjectId, runId))).StatusCode);
        Assert.Empty(await r.Burak.Drafts(r.ProjectId));
    }
}

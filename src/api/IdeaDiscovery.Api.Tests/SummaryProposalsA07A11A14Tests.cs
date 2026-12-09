using System.Net;
using System.Text.Json;
using static IdeaDiscovery.Api.Tests.ConversationsTestSupport;
using static IdeaDiscovery.Api.Tests.LeadHelpers;
using static IdeaDiscovery.Api.Tests.LeadTestSupport;
using static IdeaDiscovery.Api.Tests.SummaryProposalsTestSupport;
using static IdeaDiscovery.Api.Tests.SummaryTestSupport;

namespace IdeaDiscovery.Api.Tests;

// PRD §8 A07 (summary part), A11 and A14, and §4.4/§5.1 (owners never see a proposal before
// Burak approves), written against the summary part 2 contract before the feature exists.
// Rooms start in Off mode unless a test says otherwise, so owners' messages cause no chat
// drafts and the fake model answers only the summary runs.
public class SummaryProposalsA07A11A14Tests
{
    private const string Marker = "ZQX-PROPOSAL-TEXT-6612";

    private static async Task<ProposalRoom> OffRoom(RoomsFactory f)
    {
        var r = await NewProposalRoom(f);
        await r.SetMode("off");
        return r;
    }

    // ---- A07: Automatic mode, summary part ----

    [Fact]
    public async Task A07_automatic_a_proposal_is_not_shown_to_owners_and_approving_it_never_confirms()
    {
        using var f = new RoomsFactory();
        var r = await NewProposalRoom(f);
        await r.SetMode("automatic");
        f.QueueAnswer("Thank you. How do orders reach you today?");
        var said = await r.Says(r.Owner1, "Orders reach us by phone.");
        await WaitUntil(
            () => r.Burak.ReadAny(r.ProjectId, r.Number).GetAwaiter().GetResult().Any(m => m.AuthorKind == "assistant"),
            "the Lead's reply");

        var finished = await r.AskAndWait(Fenced(Answer(Add("early", $"Orders reach us by phone. {Marker}", said))));

        Assert.Equal("done", finished.State);
        var proposal = Assert.Single(finished.Proposals);
        Assert.Equal("ready", proposal.GetProperty("state").GetString());
        Assert.Equal("add", proposal.GetProperty("action").GetString());
        Assert.Equal("early", proposal.GetProperty("group").GetString());
        foreach (var owner in new[] { r.Owner1, r.Owner2 })
        {
            Assert.Empty(await owner.Summary(r.ProjectId));
            var raw = await r.OwnerEverything(owner);
            Assert.DoesNotContain(Marker, raw);
            Assert.DoesNotContain("sources", raw);
        }

        var statement = await r.Burak.ApproveOk(r.ProjectId, proposal.ProposalId());

        Assert.Equal("early", statement.Group());
        Assert.Equal(JsonValueKind.Null, statement.GetProperty("confirmedAt").ValueKind);
        var shown = Assert.Single(await r.Owner2.Summary(r.ProjectId));
        Assert.Equal("early", shown.Group());
        Assert.Equal(JsonValueKind.Null, shown.GetProperty("confirmedAt").ValueKind);
        Assert.Empty((await r.Burak.ReadProposals(r.ProjectId)).Proposals);
    }

    [Fact]
    public async Task A07_a_proposal_for_the_confirmed_group_is_dropped()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        var said = await r.Says(r.Owner1, "Orders reach us by phone.");

        var finished = await r.AskAndWait(Answer(Add("confirmed", "Orders reach us by phone.", said)));

        Assert.Equal("done", finished.State);
        Assert.Empty(finished.Proposals);
        Assert.Empty(await r.Burak.Summary(r.ProjectId));
    }

    [Fact]
    public async Task A07_a_reword_of_a_confirmed_statement_is_dropped_and_the_statement_stays_as_it_was()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        var said = await r.Says(r.Owner1, "Orders reach us by phone.");
        var statement = (await r.Burak.AddStatement(r.ProjectId, "early", "Orders arrive by phone.")).Id();
        Assert.Equal(HttpStatusCode.OK, (await r.Burak.Post(ConsultantSummaryUrl(r.ProjectId, statement, "confirm"))).StatusCode);

        var finished = await r.AskAndWait(Answer(Reword("S1", "early", "Orders arrive by email.", said)));

        Assert.Equal("done", finished.State);
        Assert.Empty(finished.Proposals);
        var after = await r.Burak.StatementOf(r.ProjectId, statement);
        Assert.Equal("confirmed", after.Group());
        Assert.Equal("Orders arrive by phone.", after.TextEn());
    }

    [Fact]
    public async Task A07_approving_with_the_confirmed_group_is_refused_and_nothing_is_added()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        var said = await r.Says(r.Owner1, "Orders reach us by phone.");
        var finished = await r.AskAndWait(Answer(Add("early", "Orders reach us by phone.", said)));
        var proposal = Assert.Single(finished.Proposals);

        var refused = await r.Burak.Approve(r.ProjectId, proposal.ProposalId(), new { group = "confirmed" });

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal("invalid_request", await r.Burak.ErrorCode(refused));
        Assert.Empty(await r.Burak.Summary(r.ProjectId));
        Assert.Single((await r.Burak.ReadProposals(r.ProjectId)).Proposals); // still ready
    }

    [Fact]
    public async Task A07_asking_works_in_Off_mode_and_a_run_is_done_with_its_proposal()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        var said = await r.Says(r.Owner1, "Orders reach us by phone.");

        var finished = await r.AskAndWait(Answer(Add("open", "Do orders also reach you by email?", said)));

        Assert.Equal("done", finished.State);
        Assert.Equal(r.Number, finished.Run.GetProperty("conversationNumber").GetInt32());
        var proposal = Assert.Single(finished.Proposals);
        Assert.Equal("open", proposal.GetProperty("group").GetString());
    }

    [Fact]
    public async Task A07_a_reply_that_is_not_the_agreed_JSON_fails_the_run_with_invalid_output()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        await r.Says(r.Owner1, "Orders reach us by phone.");

        var finished = await r.AskAndWait("I think orders arrive by phone.");

        Assert.Equal("failed", finished.State);
        Assert.Equal("invalid_output", finished.FailureReason);
        Assert.Empty(finished.Proposals);
        Assert.Empty(await r.Burak.Summary(r.ProjectId));
    }

    // ---- A11: different owner views ----

    [Fact]
    public async Task A11_two_owners_with_different_views_become_one_open_unconfirmed_statement_naming_both()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        var a = await r.Says(r.Owner1, "Unloading should be optional for small orders.");
        var b = await r.Says(r.Owner2, "I think unloading should always be included.");

        var finished = await r.AskAndWait(Answer(
            Add("open", "Is unloading optional or always included? The owners see it differently.", a, b)));
        var proposal = Assert.Single(finished.Proposals);
        Assert.Equal(2, proposal.SourcesOf().Count);

        var statement = await r.Burak.ApproveOk(r.ProjectId, proposal.ProposalId());

        Assert.Equal("open", statement.Group());
        Assert.Equal(JsonValueKind.Null, statement.GetProperty("confirmedAt").ValueKind);
        var said = statement.GetProperty("saidBy").EnumerateArray().Select(p => p.GetProperty("id").GetGuid()).ToList();
        Assert.Equal(new[] { r.Owner1Id, r.Owner2Id }.OrderBy(x => x), said.OrderBy(x => x));
        var ownersView = await r.Owner1.StatementOf(r.ProjectId, statement.Id());
        Assert.Equal("open", ownersView.Group());
        Assert.Empty(ownersView.Reactions());
    }

    [Fact]
    public async Task A11_a_reword_keeps_each_owners_own_reaction_and_correction_and_marks_them_as_about_the_earlier_wording()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        var a = await r.Says(r.Owner1, "Unloading should be optional for small orders.");
        var b = await r.Says(r.Owner2, "I think unloading should always be included.");
        var statement = (await r.Burak.AddStatement(r.ProjectId, "early", "Unloading is included.")).Id();
        await r.Owner1.ReactOk(r.ProjectId, statement, "right");
        f.Tick();
        await r.Owner2.ReactOk(r.ProjectId, statement, "notRight", "Not always, only for big orders.");

        var finished = await r.AskAndWait(Answer(
            Reword("S1", "open", "Unloading may be optional, but the owners differ.", a, b)));
        var proposal = Assert.Single(finished.Proposals);
        Assert.Equal("reword", proposal.GetProperty("action").GetString());
        Assert.Equal(statement, proposal.GetProperty("statementId").GetGuid());
        Assert.Equal("Unloading is included.", proposal.GetProperty("statementText").GetProperty("en").GetString());

        var shown = await r.Burak.ApproveOk(r.ProjectId, proposal.ProposalId());

        Assert.Equal(statement, shown.Id());
        Assert.Equal("open", shown.Group());
        var reactions = shown.Reactions();
        Assert.Equal(2, reactions.Count);
        var first = reactions.Single(x => x.GetProperty("personId").GetGuid() == r.Owner1Id);
        var second = reactions.Single(x => x.GetProperty("personId").GetGuid() == r.Owner2Id);
        Assert.Equal("right", first.GetProperty("kind").GetString());
        Assert.Equal("notRight", second.GetProperty("kind").GetString());
        Assert.Equal("Not always, only for big orders.", second.GetProperty("correction").GetProperty("text").GetString());
        Assert.Equal("Unloading is included.", first.GetProperty("earlierText").GetProperty("en").GetString());
        Assert.Equal("Unloading is included.", second.GetProperty("earlierText").GetProperty("en").GetString());
        var owners = await r.Owner1.StatementOf(r.ProjectId, statement);
        Assert.Equal(2, owners.Reactions().Count);
        Assert.Equal(JsonValueKind.Null, owners.GetProperty("confirmedAt").ValueKind);
    }

    // ---- A14: output source ----

    [Fact]
    public async Task A14_a_proposal_shows_Burak_the_original_message_and_its_author()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        var said = await r.Says(r.Owner1, "Siparisler bize telefonla gelir.");

        var finished = await r.AskAndWait(Answer(Add("early", "Orders reach us by phone.", said)));

        var source = Assert.Single(Assert.Single(finished.Proposals).SourcesOf());
        Assert.Equal("Siparisler bize telefonla gelir.", source.GetProperty("text").GetString());
        Assert.Equal("Ayse Owner", source.GetProperty("authorName").GetString());
        Assert.Equal("owner", source.GetProperty("authorRole").GetString());
        Assert.Equal(said, source.GetProperty("number").GetInt32());
        Assert.Equal(r.Number, source.GetProperty("conversationNumber").GetInt32());
        Assert.Equal(
            (await r.Owner1.ReadAny(r.ProjectId, r.Number)).Single().Language,
            source.GetProperty("language").GetString());
    }

    [Fact]
    public async Task A14_after_approval_Burak_sees_the_supporting_original_and_an_owner_sees_no_sources()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        var said = await r.Says(r.Owner1, "Orders reach us by phone.");
        var finished = await r.AskAndWait(Answer(Add("early", "Orders reach us by phone.", said)));
        var statement = await r.Burak.ApproveOk(r.ProjectId, Assert.Single(finished.Proposals).ProposalId());

        Assert.Equal("Orders reach us by phone.", Assert.Single(statement.SourcesOf()).GetProperty("text").GetString());
        var burakRead = await r.Burak.StatementOf(r.ProjectId, statement.Id());
        Assert.Equal("Orders reach us by phone.", Assert.Single(burakRead.SourcesOf()).GetProperty("text").GetString());
        foreach (var owner in new[] { r.Owner1, r.Owner2 })
        {
            var ownersRead = await owner.StatementOf(r.ProjectId, statement.Id());
            Assert.False(ownersRead.TryGetProperty("sources", out _));
            Assert.DoesNotContain("sources", await owner.Http.GetStringAsync(SummaryUrl(r.ProjectId)));
        }
    }

    [Fact]
    public async Task A14_a_statement_Burak_added_himself_has_an_empty_source_list_for_him()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        var statement = (await r.Burak.AddStatement(r.ProjectId)).Id();

        Assert.Empty((await r.Burak.StatementOf(r.ProjectId, statement)).SourcesOf());
    }

    [Fact]
    public async Task A14_a_cited_message_that_does_not_exist_or_is_the_assistants_drops_the_proposal()
    {
        using var f = new RoomsFactory();
        var r = await NewProposalRoom(f);
        await r.SetMode("automatic");
        f.QueueAnswer("Thank you. How do orders reach you today?");
        var said = await r.Says(r.Owner1, "Orders reach us by phone.");
        await WaitUntil(
            () => r.Burak.ReadAny(r.ProjectId, r.Number).GetAwaiter().GetResult().Any(m => m.AuthorKind == "assistant"),
            "the Lead's reply");
        var all = await r.Burak.ReadAny(r.ProjectId, r.Number);
        var assistant = all.FindIndex(m => m.AuthorKind == "assistant") + 1;
        Assert.NotEqual(said, assistant);

        var finished = await r.AskAndWait(Answer(
            Add("early", "Cites a message that does not exist.", 99),
            Add("early", "Cites the assistant's message.", assistant),
            Add("early", "Cites the assistant's message and an owner's.", said, assistant),
            Add("early", "Cites nothing.")));

        Assert.Equal("done", finished.State);
        Assert.Empty(finished.Proposals);
        Assert.Empty(await r.Burak.Summary(r.ProjectId));
    }

    [Fact]
    public async Task A14_each_proposal_is_checked_alone_so_a_good_one_survives_a_bad_one()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        var said = await r.Says(r.Owner1, "Orders reach us by phone.");

        var finished = await r.AskAndWait(Answer(
            Add("early", "Cites a message that does not exist.", 99),
            Add("early", "Orders reach us by phone.", said)));

        Assert.Equal("Orders reach us by phone.", Assert.Single(finished.Proposals).TextEn());
    }

    [Fact]
    public async Task A14_the_AI_cannot_confirm_an_item_and_only_Burak_does()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        var said = await r.Says(r.Owner1, "Orders reach us by phone.");
        var finished = await r.AskAndWait(Answer(Add("early", "Orders reach us by phone.", said)));
        var statement = await r.Burak.ApproveOk(r.ProjectId, Assert.Single(finished.Proposals).ProposalId());

        Assert.Equal("early", (await r.Burak.StatementOf(r.ProjectId, statement.Id())).Group());
        Assert.Empty(f.Audit(r.ProjectId, "summary_statement_confirmed"));
        Assert.Equal(HttpStatusCode.OK, (await r.Burak.Post(ConsultantSummaryUrl(r.ProjectId, statement.Id(), "confirm"))).StatusCode);
        Assert.Equal("confirmed", (await r.Burak.StatementOf(r.ProjectId, statement.Id())).Group());
    }

    // ---- access and states ----

    [Fact]
    public async Task Owners_are_refused_on_ask_read_approve_and_reject_and_nothing_is_asked()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        var said = await r.Says(r.Owner1, "Orders reach us by phone.");
        var finished = await r.AskAndWait(Answer(Add("early", "Orders reach us by phone.", said)));
        var proposal = Assert.Single(finished.Proposals).ProposalId();
        var calls = r.F.Fake().Calls.Count;

        foreach (var owner in new[] { r.Owner1, r.Owner2 })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await owner.Ask(r.ProjectId)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await owner.Http.GetAsync(ProposalsUrl(r.ProjectId))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await owner.Approve(r.ProjectId, proposal)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await owner.Reject(r.ProjectId, proposal)).StatusCode);
        }

        Assert.Equal(calls, r.F.Fake().Calls.Count);
        Assert.Empty(await r.Burak.Summary(r.ProjectId));
        Assert.Single((await r.Burak.ReadProposals(r.ProjectId)).Proposals);
    }

    [Fact]
    public async Task A_signed_out_caller_is_refused()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        var stranger = f.NewPerson();

        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.Http.GetAsync(ProposalsUrl(r.ProjectId))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.Ask(r.ProjectId)).StatusCode);
    }

    [Fact]
    public async Task A_proposal_id_used_under_another_project_is_not_found()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        var said = await r.Says(r.Owner1, "Orders reach us by phone.");
        var finished = await r.AskAndWait(Answer(Add("early", "Orders reach us by phone.", said)));
        var proposal = Assert.Single(finished.Proposals).ProposalId();
        var other = await r.Burak.CreateProject("Another idea");

        Assert.Equal(HttpStatusCode.NotFound, (await r.Burak.Approve(other, proposal)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await r.Burak.Reject(other, proposal)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await r.Burak.Approve(r.ProjectId, Guid.NewGuid())).StatusCode);
        Assert.Empty(await r.Burak.Summary(other));
        Assert.Empty(await r.Burak.Summary(r.ProjectId));
        Assert.Single((await r.Burak.ReadProposals(r.ProjectId)).Proposals);
    }

    [Fact]
    public async Task Approving_twice_or_after_rejecting_is_refused_with_not_ready_and_adds_one_statement_only()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        var a = await r.Says(r.Owner1, "Orders reach us by phone.");
        var finished = await r.AskAndWait(Answer(
            Add("early", "Orders reach us by phone.", a),
            Add("open", "Do orders also reach you by email?", a)));
        Assert.Equal(2, finished.Proposals.Count);
        var approved = finished.Proposals[0].ProposalId();
        var rejected = finished.Proposals[1].ProposalId();

        await r.Burak.ApproveOk(r.ProjectId, approved);
        Assert.Equal(HttpStatusCode.NoContent, (await r.Burak.Reject(r.ProjectId, rejected)).StatusCode);

        foreach (var response in new[]
        {
            await r.Burak.Approve(r.ProjectId, approved), await r.Burak.Approve(r.ProjectId, rejected),
            await r.Burak.Reject(r.ProjectId, approved), await r.Burak.Reject(r.ProjectId, rejected),
        })
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal("not_ready", await r.Burak.ErrorCode(response));
        }
        Assert.Single(await r.Burak.Summary(r.ProjectId));
        Assert.Empty((await r.Burak.ReadProposals(r.ProjectId)).Proposals);
        Assert.Contains(f.Audit(r.ProjectId), x => x.Action == "summary_proposal_approved");
        Assert.Contains(f.Audit(r.ProjectId), x => x.Action == "summary_proposal_rejected");
    }

    // ---- privacy: owners never see a proposal before Burak approves ----

    [Fact]
    public async Task Owners_read_no_trace_of_a_proposal_before_approval_and_only_the_approved_wording_after()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        var said = await r.Says(r.Owner1, "Orders reach us by phone.");
        var finished = await r.AskAndWait(Answer(Add("early", $"Orders reach us by phone. {Marker}", said)));
        var proposal = Assert.Single(finished.Proposals);

        foreach (var owner in new[] { r.Owner1, r.Owner2 })
            Assert.DoesNotContain(Marker, await r.OwnerEverything(owner));

        // Burak edits the wording on approval; owners see only what he approved.
        await r.Burak.ApproveOk(r.ProjectId, proposal.ProposalId(),
            new { text = new { en = "Orders reach us by phone, as Burak worded it.", tr = "Siparisler telefonla gelir." } });
        var shown = Assert.Single(await r.Owner2.Summary(r.ProjectId));
        Assert.Equal("Orders reach us by phone, as Burak worded it.", shown.TextEn());
        Assert.DoesNotContain(Marker, await r.OwnerEverything(r.Owner2));
    }

    [Fact]
    public async Task A_rejected_proposal_leaves_owners_reads_unchanged()
    {
        using var f = new RoomsFactory();
        var r = await OffRoom(f);
        var said = await r.Says(r.Owner1, "Orders reach us by phone.");
        var before = await r.OwnerEverything(r.Owner1);
        var finished = await r.AskAndWait(Answer(Add("early", $"Orders reach us by phone. {Marker}", said)));

        Assert.Equal(HttpStatusCode.NoContent, (await r.Burak.Reject(r.ProjectId, Assert.Single(finished.Proposals).ProposalId())).StatusCode);

        Assert.Equal(before, await r.OwnerEverything(r.Owner1));
        Assert.Empty(await r.Owner1.Summary(r.ProjectId));
    }
}

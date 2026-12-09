using System.Net;
using System.Text.Json;
using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Lead;
using IdeaDiscovery.Api.Summary;
using static IdeaDiscovery.Api.Tests.ConversationsTestSupport;
using static IdeaDiscovery.Api.Tests.LeadHelpers;
using static IdeaDiscovery.Api.Tests.LeadTestSupport;
using static IdeaDiscovery.Api.Tests.SummaryProposalsTestSupport;
using static IdeaDiscovery.Api.Tests.SummaryTestSupport;

namespace IdeaDiscovery.Api.Tests;

// The parser of the model's answer to a summary run, and what the run sends to the model.
public class SummaryProposalOutputTests
{
    private static readonly Guid Early = Guid.NewGuid();
    private static readonly Guid Open = Guid.NewGuid();
    private static readonly Guid Confirmed = Guid.NewGuid();

    private static readonly Dictionary<string, SummaryProposalOutput.StatementRef> Refs = new()
    {
        ["S1"] = new(Early, SummaryGroup.Early, 2, default),
        ["S2"] = new(Open, SummaryGroup.Open, 1, default),
        ["S3"] = new(Confirmed, SummaryGroup.Confirmed, 1, default),
    };

    private static readonly HashSet<int> Messages = [1, 2, 4];

    private static SummaryProposalOutput.Result Parse(string? output) => SummaryProposalOutput.Parse(output, Refs, Messages);

    private static string One(string action, string group, string? statement = null, string en = "A", string tr = "B", string messages = "[1]") =>
        "{\"proposals\":[{\"action\":\"" + action + "\",\"group\":\"" + group + "\","
        + (statement is null ? "" : "\"statement\":\"" + statement + "\",")
        + "\"text\":{\"en\":\"" + en + "\",\"tr\":\"" + tr + "\"},\"messages\":" + messages + "}]}";

    [Fact]
    public void A_valid_answer_is_kept_whole_and_a_json_fence_is_accepted()
    {
        var plain = Parse(One("add", "early"));
        var fenced = Parse("```json\n" + One("add", "early") + "\n```");

        Assert.True(plain.Valid);
        var kept = Assert.Single(plain.Proposals);
        Assert.Equal(SummaryProposalAction.Add, kept.Action);
        Assert.Equal(SummaryGroup.Early, kept.Group);
        Assert.Equal("A", kept.Texts["en"]);
        Assert.Equal([1], kept.Messages);
        Assert.Single(fenced.Proposals);
    }

    [Theory]
    [InlineData("I think orders arrive by phone.")]
    [InlineData("{}")]
    [InlineData("{\"proposals\":{}}")]
    [InlineData("[]")]
    [InlineData("")]
    public void An_answer_that_is_not_the_agreed_shape_is_invalid(string output)
    {
        Assert.False(Parse(output).Valid);
        Assert.False(Parse(null).Valid);
    }

    [Fact]
    public void An_empty_list_is_valid_and_keeps_nothing()
    {
        var result = Parse("{\"proposals\":[]}");

        Assert.True(result.Valid);
        Assert.Empty(result.Proposals);
    }

    [Theory]
    [InlineData("remove", "early", null, "A", "B", "[1]")]       // not add or reword
    [InlineData("add", "confirmed", null, "A", "B", "[1]")]      // never Confirmed
    [InlineData("add", "other", null, "A", "B", "[1]")]          // unknown group
    [InlineData("add", "early", null, "", "B", "[1]")]           // empty English
    [InlineData("add", "early", null, "A", "  ", "[1]")]         // empty Turkish
    [InlineData("add", "early", null, "A", "B", "[]")]           // add with no message
    [InlineData("add", "early", null, "A", "B", "[3]")]          // not a message that was sent
    [InlineData("add", "early", null, "A", "B", "[1,3]")]        // one bad number drops it all
    [InlineData("add", "early", null, "A", "B", "[\"1\"]")]      // not a number
    [InlineData("reword", "early", "S9", "A", "B", "[1]")]       // unknown ref
    [InlineData("reword", "early", "S3", "A", "B", "[1]")]       // a confirmed statement
    [InlineData("reword", "early", null, "A", "B", "[1]")]       // no ref
    public void A_bad_proposal_is_dropped(string action, string group, string? statement, string en, string tr, string messages)
    {
        var result = Parse(One(action, group, statement, en, tr, messages));

        Assert.True(result.Valid);
        Assert.Empty(result.Proposals);
    }

    [Fact]
    public void A_text_over_the_limit_is_dropped()
    {
        var result = Parse(One("add", "early", en: new string('x', SummaryEndpoints.MaxTextLength + 1)));

        Assert.Empty(result.Proposals);
        Assert.Single(Parse(One("add", "early", en: new string('x', SummaryEndpoints.MaxTextLength))).Proposals);
    }

    [Fact]
    public void A_reword_names_its_statement_and_a_second_one_for_it_is_dropped()
    {
        var answer = "{\"proposals\":["
            + "{\"action\":\"reword\",\"statement\":\"S1\",\"group\":\"open\",\"text\":{\"en\":\"First\",\"tr\":\"Bir\"},\"messages\":[2]},"
            + "{\"action\":\"reword\",\"statement\":\"S1\",\"group\":\"early\",\"text\":{\"en\":\"Second\",\"tr\":\"Iki\"},\"messages\":[2]},"
            + "{\"action\":\"reword\",\"statement\":\"S2\",\"group\":\"early\",\"text\":{\"en\":\"Other\",\"tr\":\"Baska\"},\"messages\":[4]}]}";

        var result = Parse(answer);

        Assert.Equal(["First", "Other"], result.Proposals.Select(p => p.Texts["en"]));
        var first = result.Proposals[0];
        Assert.Equal(Early, first.Statement!.Id);
        Assert.Equal(2, first.Statement.Version);
        Assert.Equal(SummaryGroup.Open, first.Group);
    }

    [Fact]
    public void At_most_five_are_kept_in_order()
    {
        var items = Enumerable.Range(1, 8).Select(i =>
            "{\"action\":\"add\",\"group\":\"early\",\"text\":{\"en\":\"E" + i + "\",\"tr\":\"T" + i + "\"},\"messages\":[1]}");
        var result = Parse("{\"proposals\":[" + string.Join(",", items) + "]}");

        Assert.Equal(["E1", "E2", "E3", "E4", "E5"], result.Proposals.Select(p => p.Texts["en"]));
    }

    // ---- what the run sends ----

    [Fact]
    public async Task The_context_has_the_summary_with_reactions_and_the_messages_escaped_and_no_addresses_or_drafts()
    {
        using var f = new RoomsFactory();
        var r = await NewProposalRoom(f);
        await r.SetMode("off");
        var said = await r.Says(r.Owner1, "Orders reach us by <phone> & email.");
        var statement = (await r.Burak.AddStatement(r.ProjectId, "early", "Orders arrive by phone.")).Id();
        await r.Owner2.ReactOk(r.ProjectId, statement, "notRight", "Not only by <phone>.");

        await r.AskAndWait(Answer());

        var context = Assert.Single(f.Fake().Calls).Context;
        Assert.Contains("<statement ref=\"S1\" group=\"early\">", context);
        Assert.Contains("Orders arrive by phone.", context);
        Assert.Contains("<reaction person=\"Mehmet Owner\" kind=\"not right\">", context);
        Assert.Contains("Not only by &lt;phone&gt;.", context);
        Assert.Contains($"<message number=\"{said}\" writer=\"Ayse Owner\" role=\"owner\"", context);
        Assert.Contains("Orders reach us by &lt;phone&gt; &amp; email.", context);
        Assert.DoesNotContain("<phone>", context);
        Assert.DoesNotContain("@example.com", context);
        Assert.Equal(LeadRequestKind.SummaryProposals, f.Fake().Calls[0].Kind);
    }

    [Fact]
    public async Task A_second_ask_while_a_run_is_open_is_refused()
    {
        using var f = new RoomsFactory();
        var r = await NewProposalRoom(f);
        await r.SetMode("off");
        var gate = new TaskCompletionSource<string>();
        f.Fake().Respond((_, _) => gate.Task);

        Assert.Equal(HttpStatusCode.Accepted, (await r.Burak.Ask(r.ProjectId)).StatusCode);
        var second = await r.Burak.Ask(r.ProjectId);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("run_in_progress", await r.Burak.ErrorCode(second));
        gate.SetResult(Answer());
        await r.Burak.WaitForRun(r.ProjectId);
    }

    [Fact]
    public async Task A_reword_of_a_statement_edited_since_the_run_is_refused_and_nothing_changes()
    {
        using var f = new RoomsFactory();
        var r = await NewProposalRoom(f);
        await r.SetMode("off");
        var said = await r.Says(r.Owner1, "Orders reach us by phone.");
        var statement = (await r.Burak.AddStatement(r.ProjectId, "early", "Orders arrive by phone.")).Id();
        var finished = await r.AskAndWait(Answer(Reword("S1", "early", "Orders arrive by phone or email.", said)));
        var proposal = Assert.Single(finished.Proposals).ProposalId();
        Assert.Equal(HttpStatusCode.OK, (await r.Burak.Edit(r.ProjectId, statement, "Orders arrive by phone, mostly.", "Siparisler cogunlukla telefonla gelir.")).StatusCode);

        var refused = await r.Burak.Approve(r.ProjectId, proposal);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("statement_changed", await r.Burak.ErrorCode(refused));
        Assert.Equal("Orders arrive by phone, mostly.", (await r.Burak.StatementOf(r.ProjectId, statement)).TextEn());
        Assert.Single((await r.Burak.ReadProposals(r.ProjectId)).Proposals); // still ready: the refusal changed nothing
    }

    [Fact]
    public async Task A_proposal_is_stale_after_a_person_writes_and_a_new_ask_closes_the_waiting_ones()
    {
        using var f = new RoomsFactory();
        var r = await NewProposalRoom(f);
        await r.SetMode("off");
        var said = await r.Says(r.Owner1, "Orders reach us by phone.");
        var first = await r.AskAndWait(Answer(Add("early", "Orders reach us by phone.", said)));
        Assert.False(Assert.Single(first.Proposals).GetProperty("stale").GetBoolean());

        await r.Says(r.Owner2, "Sometimes by email.");
        Assert.True(Assert.Single((await r.Burak.ReadProposals(r.ProjectId)).Proposals).GetProperty("stale").GetBoolean());

        var second = await r.AskAndWait(Answer(), ignoring: first.RunId);
        Assert.Equal("done", second.State);
        Assert.Empty(second.Proposals);
    }

    [Fact]
    public async Task Without_an_answer_queued_the_development_model_proposes_one_early_statement_from_the_newest_owner_message()
    {
        using var f = new RoomsFactory();
        var r = await NewProposalRoom(f);
        await r.SetMode("off");
        await r.Says(r.Owner1, "Orders reach us by phone.");
        var newest = await r.Says(r.Owner2, "Sometimes by email.");

        Assert.Equal(HttpStatusCode.Accepted, (await r.Burak.Ask(r.ProjectId)).StatusCode);
        var finished = await r.Burak.WaitForRun(r.ProjectId);

        Assert.Equal("done", finished.State);
        var proposal = Assert.Single(finished.Proposals);
        Assert.Equal("early", proposal.GetProperty("group").GetString());
        Assert.Equal(newest, Assert.Single(proposal.SourcesOf()).GetProperty("number").GetInt32());
    }

    [Fact]
    public async Task A_reword_of_a_statement_whose_group_changed_since_the_run_is_refused()
    {
        using var f = new RoomsFactory();
        var r = await NewProposalRoom(f);
        await r.SetMode("off");
        var said = await r.Says(r.Owner1, "Orders reach us by phone.");
        var statement = (await r.Burak.AddStatement(r.ProjectId, "early", "Orders arrive by phone.", "Siparisler telefonla gelir.")).Id();
        var finished = await r.AskAndWait(Answer(Reword("S1", "early", "Orders arrive by phone or email.", said)));
        var proposal = Assert.Single(finished.Proposals).ProposalId();
        f.Tick();
        // Same wording, so the version stays; only the group moves.
        Assert.Equal(HttpStatusCode.OK, (await r.Burak.Edit(r.ProjectId, statement, "Orders arrive by phone.", "Siparisler telefonla gelir.", group: "open")).StatusCode);

        var refused = await r.Burak.Approve(r.ProjectId, proposal);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("statement_changed", await r.Burak.ErrorCode(refused));
        Assert.Equal("open", (await r.Burak.StatementOf(r.ProjectId, statement)).Group());
    }

    [Fact]
    public async Task The_context_names_who_said_a_statement()
    {
        using var f = new RoomsFactory();
        var r = await NewProposalRoom(f);
        await r.SetMode("off");
        var said = await r.Says(r.Owner1, "Orders reach us by phone.");
        await r.Burak.AddStatement(r.ProjectId, "early", "Orders arrive by phone.", "Siparisler telefonla gelir.", saidBy: [r.Owner1Id, r.Owner2Id]);
        var finished = await r.AskAndWait(Answer(Add("early", "Orders reach us by phone.", said)));
        Assert.Single(finished.Proposals);

        Assert.Contains("<statement ref=\"S1\" group=\"early\" said_by=\"Ayse Owner, Mehmet Owner\">", Assert.Single(f.Fake().Calls).Context);
    }
}

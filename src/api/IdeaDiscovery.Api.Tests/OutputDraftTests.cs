using System.Net;
using System.Text.Json;
using IdeaDiscovery.Api.Data;
using static IdeaDiscovery.Api.Tests.ConversationsTestSupport;
using static IdeaDiscovery.Api.Tests.LeadTestSupport;
using static IdeaDiscovery.Api.Tests.ProjectsTestSupport;
using static IdeaDiscovery.Api.Tests.SpecialistRunsTestSupport;
using static IdeaDiscovery.Api.Tests.SummaryProposalsTestSupport;

namespace IdeaDiscovery.Api.Tests;

// The Summary Editor's drafts of the idea snapshot and the next-conversation guide: Burak's only
// until he approves one (docs/engineering.md 10, 11).
public class OutputDraftTests
{
    private const string Marker = "ZQX-DRAFT-TEXT-5512";
    private const string Editor = "summary_editor";

    private static string Drafts(Guid project) => $"/consultant/projects/{project}/output-drafts";

    private static object Both(string text) => new { en = text, tr = text + " (TR)" };

    private static string SnapshotAnswer(string text, int message) => JsonSerializer.Serialize(new
    {
        text = Both(text),
        said = new[] { new { message, point = Marker + " said" } },
        inferred = new[] { Marker + " inferred" },
        open = Array.Empty<string>(),
    });

    private static async Task<(ProposalRoom Room, int Said)> Room(RoomsFactory f)
    {
        var r = await NewProposalRoom(f);
        await r.SetMode("off"); // asking works in every mode, and the Lead stays out of the way
        var said = await r.Says(r.Owner1, "Orders reach us by phone.");
        return (r, said);
    }

    private static async Task<JsonElement> Run(ProposalRoom r, object body)
    {
        var response = await r.Burak.Post(RunsUrl(r.ProjectId), body);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var queued = (await r.Burak.Json(response)).GetProperty("run");
        return await r.Burak.WaitForAgentRun(r.ProjectId, queued.GetProperty("id").GetGuid());
    }

    private static Task<JsonElement> SnapshotRun(ProposalRoom r) => Run(r, new { role = Editor, output = "idea-snapshot" });

    private static async Task<List<JsonElement>> ReadDrafts(ProposalRoom r)
    {
        var response = await r.Burak.Http.GetAsync(Drafts(r.ProjectId));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await r.Burak.Json(response)).GetProperty("drafts").EnumerateArray().ToList();
    }

    private static async Task<JsonElement> DraftOne(ProposalRoom r, int said, string text = Marker)
    {
        r.F.QueueAnswer(SnapshotAnswer(text, said));
        Assert.Equal("done", (await SnapshotRun(r)).GetProperty("state").GetString());
        return Assert.Single(await ReadDrafts(r));
    }

    private static string Decide(Guid project, JsonElement draft, string decision) =>
        $"{Drafts(project)}/{draft.GetProperty("id").GetGuid()}/{decision}";

    private static async Task<string> OwnerView(ProposalRoom r)
    {
        var idea = await r.Owner1.Http.GetAsync($"/projects/{r.ProjectId}/idea");
        var conversations = await r.Owner1.Http.GetAsync(ConversationsUrl(r.ProjectId));
        Assert.Equal(HttpStatusCode.OK, idea.StatusCode);
        Assert.Equal(HttpStatusCode.OK, conversations.StatusCode);
        return await idea.Content.ReadAsStringAsync() + await conversations.Content.ReadAsStringAsync();
    }

    [Fact]
    public async Task A_draft_carries_what_it_rests_on_and_owners_read_nothing_of_it()
    {
        using var f = new RoomsFactory();
        var (r, said) = await Room(f);

        var draft = await DraftOne(r, said);

        Assert.Equal("idea-snapshot", draft.GetProperty("output").GetString());
        Assert.Equal(Marker, draft.GetProperty("content").GetProperty("text").GetProperty("en").GetString());
        Assert.Equal(said, draft.GetProperty("said")[0].GetProperty("message").GetInt32());
        Assert.Equal("Orders reach us by phone.", draft.GetProperty("sources")[0].GetProperty("text").GetString());
        Assert.False(draft.GetProperty("newMessages").GetBoolean());
        Assert.False(draft.GetProperty("newerVersion").GetBoolean());
        Assert.DoesNotContain(Marker, await OwnerView(r));
        // Nothing was posted, and Burak's current version is still none.
        Assert.Single(await r.Owner1.ReadAny(r.ProjectId, r.Number));
        var current = await r.Burak.Json(await r.Burak.Http.GetAsync($"/consultant/projects/{r.ProjectId}/outputs/idea-snapshot"));
        Assert.Equal(JsonValueKind.Null, current.GetProperty("current").ValueKind);
        // The audit log never holds the text.
        Assert.DoesNotContain(r.F.WithDb(db => db.AuditEvents.Select(a => a.Details).ToList()), d => d?.Contains(Marker) == true);
    }

    [Fact]
    public async Task What_was_said_never_cites_the_assistant_or_an_unseen_number()
    {
        using var f = new RoomsFactory();
        var (r, said) = await Room(f);
        f.WithDb(db =>
        {
            var conversation = db.Conversations.Single(c => c.ProjectId == r.ProjectId && c.Number == r.Number);
            db.Messages.Add(new Data.Message
            {
                Id = Guid.NewGuid(), ConversationId = conversation.Id, AuthorKind = MessageAuthorKind.Assistant,
                Sequence = said + 1, Text = "So orders come by phone?", Language = "en", CreatedAt = f.Now,
            });
            return db.SaveChanges();
        });
        r.F.QueueAnswer(JsonSerializer.Serialize(new
        {
            text = Both(Marker),
            said = new[] { said, said + 1, 999 }.Select(message => new { message, point = "Phone." }),
            inferred = Array.Empty<string>(),
            open = Array.Empty<string>(),
        }));

        Assert.Equal("done", (await SnapshotRun(r)).GetProperty("state").GetString());

        var draft = Assert.Single(await ReadDrafts(r));
        var line = Assert.Single(draft.GetProperty("said").EnumerateArray());
        Assert.Equal(said, line.GetProperty("message").GetInt32());
        Assert.Single(draft.GetProperty("sources").EnumerateArray());
    }

    [Fact]
    public async Task Approving_makes_the_version_owners_read_as_Burak_edited_it()
    {
        using var f = new RoomsFactory();
        var (r, said) = await Room(f);
        var draft = await DraftOne(r, said);

        var approved = await r.Burak.Post(Decide(r.ProjectId, draft, "approve"), new { text = Both("As Burak wrote it") });

        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        var view = await OwnerView(r);
        Assert.Contains("As Burak wrote it", view);
        Assert.DoesNotContain(Marker, view);
        Assert.Empty(await ReadDrafts(r));
        var again = await r.Burak.Post(Decide(r.ProjectId, draft, "approve"), new { text = Both("Twice") });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task A_rejected_draft_is_gone_and_owners_never_read_it()
    {
        using var f = new RoomsFactory();
        var (r, said) = await Room(f);
        var draft = await DraftOne(r, said);

        Assert.Equal(HttpStatusCode.NoContent, (await r.Burak.Post(Decide(r.ProjectId, draft, "reject"))).StatusCode);

        Assert.Empty(await ReadDrafts(r));
        Assert.DoesNotContain(Marker, await OwnerView(r));
        var late = await r.Burak.Post(Decide(r.ProjectId, draft, "approve"), new { text = Both("Late") });
        Assert.Equal(HttpStatusCode.Conflict, late.StatusCode);
    }

    [Fact]
    public async Task A_newer_message_or_saved_version_marks_the_draft_and_approving_it_still_wins()
    {
        using var f = new RoomsFactory();
        var (r, said) = await Room(f);
        var draft = await DraftOne(r, said);

        await r.Says(r.Owner2, "Some orders come at the door.");
        var saved = await r.Burak.Put($"/consultant/projects/{r.ProjectId}/outputs/idea-snapshot", new { text = Both("Typed since") });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        var stale = Assert.Single(await ReadDrafts(r));
        Assert.True(stale.GetProperty("newMessages").GetBoolean());
        Assert.True(stale.GetProperty("newerVersion").GetBoolean());

        var approved = await r.Burak.Post(Decide(r.ProjectId, draft, "approve"), new { text = Both("The approved draft") });
        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        Assert.Contains("The approved draft", await OwnerView(r));
    }

    [Fact]
    public async Task A_guide_draft_gives_owners_the_topic_only_once_approved()
    {
        using var f = new RoomsFactory();
        var (r, said) = await Room(f);
        r.F.QueueAnswer(JsonSerializer.Serialize(new
        {
            topic = Both("Taking orders"),
            questions = new[] { Both(Marker + " question") },
            said = new[] { new { message = said, point = "Phone." } },
            inferred = Array.Empty<string>(),
            open = Array.Empty<string>(),
        }));
        var run = await Run(r, new { role = Editor, output = "next-guide", conversation = r.Number });
        Assert.Equal("done", run.GetProperty("state").GetString());
        Assert.Equal("next-guide", run.GetProperty("output").GetString());
        var draft = Assert.Single(await ReadDrafts(r));
        Assert.DoesNotContain("Taking orders", await OwnerView(r));

        var moved = await r.Burak.Post(Decide(r.ProjectId, draft, "approve"),
            new { conversationNumber = r.Number + 1, topic = Both("Taking orders"), questions = Array.Empty<object>() });
        Assert.Equal(HttpStatusCode.BadRequest, moved.StatusCode);
        var approved = await r.Burak.Post(Decide(r.ProjectId, draft, "approve"),
            new { conversationNumber = r.Number, topic = Both("Taking orders"), questions = new[] { Both("How?") } });
        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);

        var view = await OwnerView(r);
        Assert.Contains("Taking orders", view);
        Assert.DoesNotContain("How?", view);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"text":{"en":"Only English"},"said":[],"inferred":[],"open":[]}""")]
    [InlineData("""{"text":{"en":"","tr":""},"said":[],"inferred":[],"open":[]}""")]
    [InlineData("""{"text":{"en":"A","tr":"B"}}""")]
    [InlineData("""{"text":{"en":"A","tr":"B"},"said":[],"inferred":["1","2","3","4","5","6"],"open":[]}""")]
    public async Task Output_that_fails_parsing_or_limits_is_a_failed_run_with_no_draft(string answer)
    {
        using var f = new RoomsFactory();
        var (r, _) = await Room(f);
        r.F.QueueAnswer(answer);

        var run = await SnapshotRun(r);

        Assert.Equal("failed", run.GetProperty("state").GetString());
        Assert.Equal("invalid_output", run.GetProperty("failureReason").GetString());
        Assert.Empty(await ReadDrafts(r));
    }

    [Fact]
    public async Task Only_Burak_asks_reads_and_decides_and_a_draft_stays_in_its_project()
    {
        using var f = new RoomsFactory();
        var (r, said) = await Room(f);
        var draft = await DraftOne(r, said);
        var body = new { text = Both("No") };
        var ask = new { role = Editor, output = "idea-snapshot" };

        foreach (var (person, refusal) in new[] { (r.Owner1, HttpStatusCode.Forbidden), (f.NewPerson(), HttpStatusCode.Unauthorized) })
        {
            Assert.Equal(refusal, (await person.Http.GetAsync(Drafts(r.ProjectId))).StatusCode);
            Assert.Equal(refusal, (await person.Post(RunsUrl(r.ProjectId), ask)).StatusCode);
            Assert.Equal(refusal, (await person.Post(Decide(r.ProjectId, draft, "approve"), body)).StatusCode);
            Assert.Equal(refusal, (await person.Post(Decide(r.ProjectId, draft, "reject"))).StatusCode);
        }

        var other = await r.Burak.CreateProject();
        foreach (var project in new[] { other, Guid.NewGuid() })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await r.Burak.Post(Decide(project, draft, "approve"), body)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await r.Burak.Post(Decide(project, draft, "reject"))).StatusCode);
        }
        Assert.Single(await ReadDrafts(r));
    }

    [Fact]
    public async Task A_job_flow_draft_is_Burak_s_until_approved_and_then_the_version()
    {
        using var f = new RoomsFactory();
        var (r, said) = await Room(f);
        var steps = new[] { new { who = Both("Cook"), what = Both(Marker), unknown = false, icon = "people" } };
        r.F.QueueAnswer(JsonSerializer.Serialize(new
        {
            steps, said = new[] { new { message = said, point = "Phone." } },
            inferred = Array.Empty<string>(), open = Array.Empty<string>(),
        }));

        var run = await Run(r, new { role = "visual_mapper", output = "job-flow" });

        Assert.Equal("done", run.GetProperty("state").GetString());
        var draft = Assert.Single(await ReadDrafts(r));
        Assert.DoesNotContain(Marker, await OwnerView(r));
        Assert.Equal(HttpStatusCode.Forbidden, (await r.Owner1.Http.GetAsync(Drafts(r.ProjectId))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await r.Owner1.Post(RunsUrl(r.ProjectId), new { role = "visual_mapper", output = "job-flow" })).StatusCode);
        var approved = await r.Burak.Post(Decide(r.ProjectId, draft, "approve"), new { steps });
        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
        Assert.Contains(Marker, await OwnerView(r));
    }

    [Fact]
    public async Task A_comparison_draft_drops_the_model_s_link_and_escapes_the_focus()
    {
        using var f = new RoomsFactory();
        var (r, _) = await Room(f);
        r.F.QueueAnswer(JsonSerializer.Serialize(new
        {
            cards = new[] { new { label = Both("Orders ahead"), how = Both(Marker), url = "https://example.com/x" } },
            said = Array.Empty<object>(), inferred = Array.Empty<string>(), open = Array.Empty<string>(),
        }));

        var run = await Run(r, new { role = "domain_specialist", output = "similar-businesses", focus = "a <b>" });

        Assert.Equal("done", run.GetProperty("state").GetString());
        var draft = Assert.Single(await ReadDrafts(r));
        Assert.False(draft.GetProperty("content").GetProperty("cards")[0].TryGetProperty("url", out _));
        Assert.Contains("<focus>a &lt;b&gt;</focus>", r.F.Fake().Calls[^1].Context);
        Assert.DoesNotContain(Marker, await OwnerView(r));
    }

    [Theory]
    [InlineData("job-flow", "visual_mapper", """{"steps":[],"said":[],"inferred":[],"open":[]}""")]
    [InlineData("similar-businesses", "domain_specialist", """{"cards":["x"],"said":[],"inferred":[],"open":[]}""")]
    public async Task A_bad_job_flow_or_comparison_is_a_failed_run(string output, string role, string answer)
    {
        using var f = new RoomsFactory();
        var (r, _) = await Room(f);
        r.F.QueueAnswer(answer);

        var run = await Run(r, new { role, output });

        Assert.Equal("invalid_output", run.GetProperty("failureReason").GetString());
        Assert.Empty(await ReadDrafts(r));
    }
}

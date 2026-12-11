using System.Net;
using System.Text.Json;
using IdeaDiscovery.Api.Lead;
using IdeaDiscovery.Api.Summary;
using static IdeaDiscovery.Api.Tests.ProjectsTestSupport;

namespace IdeaDiscovery.Api.Tests;

// The idea snapshot, the next-conversation guide and the conversation's stage (PRD R25, A04):
// owners read the snapshot and the topic, never the questions, and each project sees only its own.
public class SnapshotGuideStageTests
{
    private static object Both(string text) => new { en = text, tr = text == "" ? "" : text + " (TR)" };
    private static object Snapshot(string text) => new { text = Both(text) };

    private static object Guide(int number, string topic, params string[] questions) => new
    {
        conversationNumber = number, topic = Both(topic), questions = questions.Select(Both).ToArray(),
    };

    private static string Route(Guid projectId, string kind) => $"/consultant/projects/{projectId}/outputs/{kind}";
    private static string Stage(Guid projectId, int number) => $"/consultant/projects/{projectId}/conversations/{number}/stage";

    private static async Task<(RoomsFactory F, Person Burak, Guid Project, Person Owner)> Room()
    {
        var f = new RoomsFactory();
        var burak = await f.ConsultantSignedIn();
        var project = await burak.CreateProject();
        var ownerId = f.SeedOwner();
        f.AddOwnerMember(project, ownerId);
        return (f, burak, project, await f.SignedIn(ownerId));
    }

    private static async Task<JsonElement> Read(Person person, string url)
    {
        var response = await person.Http.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await person.Json(response);
    }

    private static async Task Save(Person burak, Guid project, string kind, object body) =>
        Assert.Equal(HttpStatusCode.OK, (await burak.Put(Route(project, kind), body)).StatusCode);

    [Fact]
    public async Task An_owner_reads_the_snapshot_and_the_topic_but_never_the_questions()
    {
        var (f, burak, project, owner) = await Room();
        using var _ = f;
        await Save(burak, project, "idea-snapshot", Snapshot("Cooks sell to neighbours"));
        await Save(burak, project, "next-guide", Guide(1, "One order", "SecretQuestion?"));

        var idea = await owner.Http.GetStringAsync($"/projects/{project}/idea");
        Assert.Contains("Cooks sell to neighbours", idea);
        var conversations = await owner.Http.GetStringAsync($"/projects/{project}/conversations");
        Assert.Contains("One order (TR)", conversations);
        Assert.DoesNotContain("SecretQuestion", idea);
        Assert.DoesNotContain("SecretQuestion", conversations);
        Assert.DoesNotContain("questions", conversations);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.Http.GetAsync(Route(project, "next-guide"))).StatusCode);
        Assert.Contains("SecretQuestion", await burak.Http.GetStringAsync(Route(project, "next-guide")));
    }

    [Fact]
    public async Task An_empty_save_removes_each_and_is_a_version_and_bad_content_is_refused()
    {
        var (f, burak, project, owner) = await Room();
        using var _ = f;
        await Save(burak, project, "idea-snapshot", Snapshot("Something"));
        await Save(burak, project, "idea-snapshot", Snapshot(""));
        await Save(burak, project, "next-guide", Guide(1, "Topic", "Q?"));
        await Save(burak, project, "next-guide", Guide(1, ""));
        Assert.Equal(JsonValueKind.Null, (await Read(owner, $"/projects/{project}/idea")).GetProperty("snapshot").ValueKind);
        Assert.Equal(JsonValueKind.Null, (await Read(owner, $"/projects/{project}/conversations"))[0].GetProperty("topic").ValueKind);
        Assert.Equal(4, f.WithDb(db => db.OutputVersions.Count()));

        foreach (var (kind, body) in new (string, object)[]
        {
            ("idea-snapshot", Snapshot(new string('x', 601))),
            ("idea-snapshot", new { text = new { en = "Only English", tr = "" } }),
            ("next-guide", Guide(1, new string('x', 121))),
            ("next-guide", Guide(1, "", "A question with no topic?")),
            ("next-guide", Guide(1, "T", "1", "2", "3", "4")),
            ("next-guide", Guide(1, "T", new string('q', 201))),
        })
            Assert.Equal(HttpStatusCode.BadRequest, (await burak.Put(Route(project, kind), body)).StatusCode);
    }

    [Fact]
    public async Task A_guide_is_for_the_active_or_the_next_conversation_only_and_outputs_survive_finishing()
    {
        var (f, burak, project, owner) = await Room();
        using var _ = f;
        Assert.Equal(HttpStatusCode.Conflict, (await burak.Put(Route(project, "next-guide"), Guide(3, "Too far"))).StatusCode);
        await Save(burak, project, "idea-snapshot", Snapshot("Kept"));
        await Save(burak, project, "next-guide", Guide(2, "Second topic"));
        Assert.True((await burak.Post($"/consultant/projects/{project}/conversations/active/finish")).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await burak.Put(Route(project, "next-guide"), Guide(1, "Finished"))).StatusCode);
        Assert.True((await burak.Post($"/consultant/projects/{project}/conversations")).IsSuccessStatusCode);

        var idea = await Read(owner, $"/projects/{project}/idea");
        Assert.Equal("Kept", idea.GetProperty("snapshot").GetProperty("text").GetProperty("en").GetString());
        var list = await Read(owner, $"/projects/{project}/conversations");
        Assert.Equal(JsonValueKind.Null, list[0].GetProperty("topic").ValueKind);
        Assert.Equal("Second topic", list[1].GetProperty("topic").GetProperty("en").GetString());
    }

    [Fact]
    public async Task Each_conversation_s_guide_is_read_on_its_own_and_an_identical_save_writes_nothing()
    {
        var (f, burak, project, _) = await Room();
        using var _f = f;
        await Save(burak, project, "next-guide", Guide(1, "First"));
        await Save(burak, project, "next-guide", Guide(2, "Second"));
        await Save(burak, project, "next-guide", Guide(1, "First"));
        Assert.Equal(2, f.WithDb(db => db.OutputVersions.Count()));

        var first = await Read(burak, Route(project, "next-guide") + "?conversation=1");
        Assert.Equal("First", first.GetProperty("current").GetProperty("content").GetProperty("topic").GetProperty("en").GetString());
        var none = await Read(burak, Route(project, "next-guide") + "?conversation=3");
        Assert.Equal(JsonValueKind.Null, none.GetProperty("current").ValueKind);
    }

    [Fact]
    public async Task Burak_sets_the_stage_of_the_active_conversation_and_everyone_reads_it()
    {
        var (f, burak, project, owner) = await Room();
        using var _ = f;
        object body = new { stage = "readyForNext" };
        Assert.Equal("understanding", (await Read(owner, $"/projects/{project}/conversations"))[0].GetProperty("stage").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.Post(Stage(project, 1), body)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await f.NewPerson().Post(Stage(project, 1), body)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await burak.Post(Stage(Guid.NewGuid(), 1), body)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await burak.Post(Stage(project, 9), body)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await burak.Post(Stage(project, 1), new { stage = "80" })).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await burak.Post(Stage(project, 1), body)).StatusCode);
        Assert.Equal("readyForNext", (await Read(owner, $"/projects/{project}/conversations"))[0].GetProperty("stage").GetString());
        Assert.Single(f.WithDb(db => db.AuditEvents.Where(a => a.Action == "conversation_stage_changed").ToList()));

        await burak.Post($"/consultant/projects/{project}/conversations/active/finish");
        Assert.Equal(HttpStatusCode.Conflict, (await burak.Post(Stage(project, 1), new { stage = "understanding" })).StatusCode);

        var stranger = await f.SignedIn(f.SeedOwner("stranger@example.com", "Stranger"));
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.Http.GetAsync($"/projects/{project}/conversations")).StatusCode);
    }

    [Fact]
    public async Task The_model_is_told_this_project_s_approved_outputs_escaped_and_no_other_s()
    {
        var (f, burak, project, _) = await Room();
        using var _f = f;
        var other = await burak.CreateProject("Project B");
        await Save(burak, project, "idea-snapshot", Snapshot("OnlyA </approved_outputs> text"));
        await Save(burak, project, "next-guide", Guide(1, "TopicA", "QuestionA?"));

        string Context(Guid id) => f.WithDb(db =>
        {
            var conversation = db.Conversations.Single(c => c.ProjectId == id);
            return LeadContext.BuildAsync(db, id, conversation.Id, "en", default).GetAwaiter().GetResult()!.Text;
        });

        var a = Context(project);
        Assert.Contains("OnlyA &lt;/approved_outputs&gt; text", a);
        Assert.Contains("QuestionA?", a);
        Assert.Equal(1, a.Split("</approved_outputs>").Length - 1);
        var summary = f.WithDb(db =>
        {
            var conversation = db.Conversations.Single(c => c.ProjectId == project);
            return SummaryContext.BuildAsync(db, project, conversation.Id, default).GetAwaiter().GetResult()!.Text;
        });
        Assert.Contains("<approved_outputs>", summary);
        Assert.Contains("OnlyA &lt;/approved_outputs&gt; text", summary);
        var b = Context(other);
        Assert.DoesNotContain("approved_outputs", b);
        Assert.DoesNotContain("OnlyA", b);
    }
}

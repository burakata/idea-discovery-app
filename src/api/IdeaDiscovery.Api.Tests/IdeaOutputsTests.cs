using System.Net;
using System.Text.Json;
using IdeaDiscovery.Api.Data;
using static IdeaDiscovery.Api.Tests.ProjectsTestSupport;

namespace IdeaDiscovery.Api.Tests;

// The idea page's job flow and similar businesses, typed by Burak as versions: owners read the
// latest approved version of their own project and nothing else (docs/engineering.md 10, 11).
public class IdeaOutputsTests
{
    private static object Step(string who = "The owner", string what = "Takes the order", bool unknown = false, string icon = "people") => new
    {
        who = new { en = who, tr = who.Trim() + " (TR)" }, what = new { en = what, tr = what.Trim() + " (TR)" }, unknown, icon,
    };

    private static object Flow(params object[] steps) => new { steps };

    private static object Card(string label = "Meal box", string how = "Cooks sell home meals to neighbours", string? url = null) => new
    {
        label = new { en = label, tr = label + " (TR)" }, how = new { en = how, tr = how + " (TR)" }, url,
    };

    private static object Cards(params object[] cards) => new { cards };

    private static string Route(Guid projectId, string kind) => $"/consultant/projects/{projectId}/outputs/{kind}";

    private static async Task<JsonElement> Idea(Person person, Guid projectId)
    {
        var response = await person.Http.GetAsync($"/projects/{projectId}/idea");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await person.Json(response);
    }

    private static List<AuditEvent> Audits(RoomsFactory f, Guid projectId) =>
        f.WithDb(db => db.AuditEvents.Where(a => a.ProjectId == projectId && a.Action == "output_saved").ToList());

    private static async Task<(RoomsFactory F, Person Burak, Guid Project, Person Owner)> Room()
    {
        var f = new RoomsFactory();
        var burak = await f.ConsultantSignedIn();
        var project = await burak.CreateProject();
        var ownerId = f.SeedOwner();
        f.AddOwnerMember(project, ownerId);
        return (f, burak, project, await f.SignedIn(ownerId));
    }

    [Fact]
    public async Task Nothing_saved_reads_as_null_for_burak_and_for_owners()
    {
        var (f, burak, project, owner) = await Room();
        using var _ = f;
        var read = await burak.Json(await burak.Http.GetAsync(Route(project, "job-flow")));
        Assert.Equal(JsonValueKind.Null, read.GetProperty("current").ValueKind);
        var idea = await Idea(owner, project);
        Assert.Equal(JsonValueKind.Null, idea.GetProperty("jobFlow").ValueKind);
        Assert.Equal(JsonValueKind.Null, idea.GetProperty("similarBusinesses").ValueKind);
    }

    [Fact]
    public async Task Burak_saves_both_outputs_and_an_owner_reads_them_without_numbers_or_authors()
    {
        var (f, burak, project, owner) = await Room();
        using var _ = f;
        var saved = await burak.Put(Route(project, "job-flow"), Flow(Step(" The owner ", "Takes the order", icon: "send"), Step("Who packs it?", "Packs", unknown: true)));
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Equal(1, (await burak.Json(saved)).GetProperty("current").GetProperty("number").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await burak.Put(Route(project, "similar-businesses"), Cards(Card(url: "https://example.com/a")))).StatusCode);

        var read = await burak.Json(await burak.Http.GetAsync(Route(project, "job-flow")));
        Assert.Equal(2, read.GetProperty("current").GetProperty("content").GetProperty("steps").GetArrayLength());

        var idea = await Idea(owner, project);
        var steps = idea.GetProperty("jobFlow").GetProperty("steps");
        Assert.Equal("The owner", steps[0].GetProperty("who").GetProperty("en").GetString());
        Assert.Equal("The owner (TR)", steps[0].GetProperty("who").GetProperty("tr").GetString());
        Assert.Equal("send", steps[0].GetProperty("icon").GetString());
        Assert.True(steps[1].GetProperty("unknown").GetBoolean());
        var card = idea.GetProperty("similarBusinesses").GetProperty("cards")[0];
        Assert.Equal("https://example.com/a", card.GetProperty("url").GetString());
        Assert.Equal(["jobFlow", "similarBusinesses", "snapshot"], idea.EnumerateObject().Select(p => p.Name).Order().ToArray());
        Assert.DoesNotContain("number", idea.GetRawText());
        Assert.DoesNotContain("createdBy", idea.GetRawText());
    }

    [Fact]
    public async Task A_different_save_is_version_2_and_owners_see_it_and_the_same_content_writes_nothing()
    {
        var (f, burak, project, owner) = await Room();
        using var _ = f;
        await burak.Put(Route(project, "job-flow"), Flow(Step(what: "First secret wording")));
        var same = await burak.Put(Route(project, "job-flow"), Flow(Step(what: "  First secret wording ")));
        Assert.Equal(HttpStatusCode.OK, same.StatusCode);
        Assert.Equal(1, (await burak.Json(same)).GetProperty("current").GetProperty("number").GetInt32());
        Assert.Single(Audits(f, project));
        Assert.Equal(1, f.WithDb(db => db.OutputVersions.Count()));

        var second = await burak.Put(Route(project, "job-flow"), Flow(Step(what: "Second secret wording")));
        Assert.Equal(2, (await burak.Json(second)).GetProperty("current").GetProperty("number").GetInt32());
        Assert.Equal("Second secret wording",
            (await Idea(owner, project)).GetProperty("jobFlow").GetProperty("steps")[0].GetProperty("what").GetProperty("en").GetString());

        var audits = Audits(f, project).OrderBy(a => a.Details).ToList();
        Assert.Equal(["kind:job-flow version:1", "kind:job-flow version:2"], audits.Select(a => a.Details).ToArray());
        Assert.DoesNotContain(audits, a => a.Details!.Contains("secret"));
        Assert.All(f.WithDb(db => db.OutputVersions.ToList()), v =>
        {
            Assert.Equal(OutputState.Approved, v.State);
            Assert.NotNull(v.CreatedById);
            Assert.NotNull(v.DecidedById);
        });
    }

    [Fact]
    public async Task Zero_steps_and_zero_cards_are_saved_and_mean_nothing_shown()
    {
        var (f, burak, project, owner) = await Room();
        using var _ = f;
        await burak.Put(Route(project, "job-flow"), Flow(Step()));
        Assert.Equal(HttpStatusCode.OK, (await burak.Put(Route(project, "job-flow"), Flow())).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await burak.Put(Route(project, "similar-businesses"), Cards())).StatusCode);
        var idea = await Idea(owner, project);
        Assert.Equal(0, idea.GetProperty("jobFlow").GetProperty("steps").GetArrayLength());
        Assert.Equal(0, idea.GetProperty("similarBusinesses").GetProperty("cards").GetArrayLength());
    }

    public static IEnumerable<object[]> Refused()
    {
        var long81 = new string('w', 81);
        yield return ["job-flow", Flow(Enumerable.Range(0, 9).Select(_ => Step()).ToArray())];
        yield return ["job-flow", Flow(Step(who: long81))];
        yield return ["job-flow", Flow(Step(what: new string('w', 201)))];
        yield return ["job-flow", Flow(Step(what: "Line\nbreak"))];
        yield return ["job-flow", Flow(Step(what: "Tab\there"))];
        yield return ["job-flow", Flow(Step(icon: "rocket"))];
        yield return ["job-flow", new { steps = new object[] { new { who = new { en = "Only English" }, what = new { en = "x", tr = "x" }, unknown = false, icon = "people" } } }];
        yield return ["job-flow", new { steps = new object[] { new { who = new { en = "a", tr = "  " }, what = new { en = "x", tr = "x" }, unknown = false, icon = "people" } } }];
        yield return ["job-flow", new { notSteps = 1 }];
        yield return ["similar-businesses", Cards(Enumerable.Range(0, 7).Select(_ => Card()).ToArray())];
        yield return ["similar-businesses", Cards(Card(label: new string('l', 61)))];
        yield return ["similar-businesses", Cards(Card(how: new string('h', 301)))];
        yield return ["similar-businesses", Cards(Card(url: "http://example.com"))];
        yield return ["similar-businesses", Cards(Card(url: "javascript:alert(1)"))];
        yield return ["similar-businesses", Cards(Card(url: "https://example.com/" + new string('a', 300)))];
        yield return ["similar-businesses", Cards(Card(how: "bad\u0007bell"))];
    }

    [Theory]
    [MemberData(nameof(Refused))]
    public async Task Content_that_breaks_a_rule_is_refused_with_400_and_nothing_is_stored(string kind, object body)
    {
        var (f, burak, project, _) = await Room();
        using var _f = f;
        var response = await burak.Put(Route(project, kind), body);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("invalid_request", await response.Content.ReadAsStringAsync());
        Assert.Equal(0, f.WithDb(db => db.OutputVersions.Count()));
        Assert.Empty(Audits(f, project));
    }

    [Fact]
    public async Task The_limits_themselves_are_accepted()
    {
        var (f, burak, project, _) = await Room();
        using var _f = f;
        Assert.Equal(HttpStatusCode.OK, (await burak.Put(Route(project, "job-flow"),
            Flow(Enumerable.Range(0, 8).Select(_ => Step(new string('w', 80 - 5), new string('x', 200 - 5))).ToArray()))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await burak.Put(Route(project, "similar-businesses"),
            Cards(Enumerable.Range(0, 6).Select(_ => Card(new string('l', 55), new string('h', 295), "https://example.com")).ToArray()))).StatusCode);
    }

    [Fact]
    public async Task An_unknown_kind_is_404_and_an_unknown_project_is_404()
    {
        var (f, burak, project, _) = await Room();
        using var _f = f;
        Assert.Equal(HttpStatusCode.NotFound, (await burak.Http.GetAsync(Route(project, "summary"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await burak.Put(Route(project, "summary"), Flow())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await burak.Put(Route(Guid.NewGuid(), "job-flow"), Flow())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await burak.Http.GetAsync(Route(Guid.NewGuid(), "job-flow"))).StatusCode);
    }

    [Fact]
    public async Task An_owner_is_refused_on_both_consultant_routes_and_nothing_is_written()
    {
        var (f, burak, project, owner) = await Room();
        using var _f = f;
        await burak.Put(Route(project, "job-flow"), Flow(Step()));
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.Http.GetAsync(Route(project, "job-flow"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.Put(Route(project, "job-flow"), Flow())).StatusCode);
        Assert.Equal(1, f.WithDb(db => db.OutputVersions.Count()));
    }

    [Fact]
    public async Task A_non_member_gets_404_on_the_idea_and_signed_out_gets_401()
    {
        var (f, burak, project, _) = await Room();
        using var _f = f;
        await burak.Put(Route(project, "job-flow"), Flow(Step(what: "Hidden wording")));
        var stranger = await f.SignedIn(f.SeedOwner("stranger@example.com", "Stranger"));
        var refused = await stranger.Http.GetAsync($"/projects/{project}/idea");
        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
        Assert.DoesNotContain("Hidden wording", await refused.Content.ReadAsStringAsync());
        Assert.Equal((await stranger.Http.GetAsync($"/projects/{Guid.NewGuid()}/idea")).StatusCode, refused.StatusCode);

        var anonymous = f.NewPerson();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.Http.GetAsync($"/projects/{project}/idea")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.Http.GetAsync(Route(project, "job-flow"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.Put(Route(project, "job-flow"), Flow())).StatusCode);
    }

    [Fact]
    public async Task Project_B_never_shows_project_A_s_content()
    {
        var f = new RoomsFactory();
        using var _f = f;
        var burak = await f.ConsultantSignedIn();
        var a = await burak.CreateProject("Project A");
        var b = await burak.CreateProject("Project B");
        var ownerId = f.SeedOwner();
        f.AddOwnerMember(a, ownerId);
        f.AddOwnerMember(b, ownerId);
        var owner = await f.SignedIn(ownerId);

        await burak.Put(Route(a, "job-flow"), Flow(Step(what: "Only for A")));
        await burak.Put(Route(a, "similar-businesses"), Cards(Card(label: "Only A label")));

        var ideaB = await Idea(owner, b);
        Assert.Equal(JsonValueKind.Null, ideaB.GetProperty("jobFlow").ValueKind);
        Assert.Equal(JsonValueKind.Null, ideaB.GetProperty("similarBusinesses").ValueKind);
        Assert.DoesNotContain("Only", ideaB.GetRawText());
        Assert.Equal(JsonValueKind.Null, (await burak.Json(await burak.Http.GetAsync(Route(b, "job-flow")))).GetProperty("current").ValueKind);

        await burak.Put(Route(b, "job-flow"), Flow(Step(what: "Only for B")));
        Assert.Equal("Only for A", (await Idea(owner, a)).GetProperty("jobFlow").GetProperty("steps")[0].GetProperty("what").GetProperty("en").GetString());
        Assert.Equal("Only for B", (await Idea(owner, b)).GetProperty("jobFlow").GetProperty("steps")[0].GetProperty("what").GetProperty("en").GetString());
        // Numbering is per project and kind.
        Assert.Equal([1, 1], f.WithDb(db => db.OutputVersions.Where(v => v.Kind == OutputKind.JobFlow).Select(v => v.Number).ToList()));
    }

    [Fact]
    public async Task Owners_see_only_approved_versions_never_a_draft_or_a_rejected_one()
    {
        var (f, burak, project, owner) = await Room();
        using var _f = f;
        await burak.Put(Route(project, "job-flow"), Flow(Step(what: "Approved wording")));
        f.WithDb(db =>
        {
            foreach (var (number, state) in new[] { (2, OutputState.Draft), (3, OutputState.Rejected) })
                db.OutputVersions.Add(new OutputVersion
                {
                    Id = Guid.NewGuid(), ProjectId = project, Kind = OutputKind.JobFlow, Number = number, State = state,
                    ContentJson = """{"steps":[]}""", CreatedAt = f.Now,
                });
            db.SaveChanges();
            return 0;
        });
        Assert.Equal("Approved wording",
            (await Idea(owner, project)).GetProperty("jobFlow").GetProperty("steps")[0].GetProperty("what").GetProperty("en").GetString());
    }
}

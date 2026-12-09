using System.Diagnostics;
using System.Net;
using System.Text.Json;
using static IdeaDiscovery.Api.Tests.ConversationsTestSupport;
using static IdeaDiscovery.Api.Tests.LeadHelpers;
using static IdeaDiscovery.Api.Tests.LeadTestSupport;

namespace IdeaDiscovery.Api.Tests;

// Helpers for the summary proposal tests (SummaryProposalsA07A11A14Tests.cs). They use only
// the public HTTP contract and the fake-model hook.
public static class SummaryProposalsTestSupport
{
    public sealed record ProposalRoom(
        RoomsFactory F, Person Burak, Guid ProjectId, int Number,
        Guid Owner1Id, Person Owner1, Guid Owner2Id, Person Owner2);

    // What the proposals route returned once a run had finished.
    public sealed record Finished(JsonElement Run, List<JsonElement> Proposals)
    {
        public string State => Run.GetProperty("state").GetString()!;
        public Guid RunId => Run.GetProperty("id").GetGuid();
        public string? FailureReason =>
            Run.GetProperty("failureReason").ValueKind == JsonValueKind.Null
                ? null
                : Run.GetProperty("failureReason").GetString();
    }

    public static string ProposalsUrl(Guid projectId) => $"/consultant/projects/{projectId}/summary-proposals";

    public static string ProposalUrl(Guid projectId, Guid proposalId, string action) =>
        $"/consultant/projects/{projectId}/summary-proposals/{proposalId}/{action}";

    // Burak, a project with its first conversation, and two owners signed in.
    public static async Task<ProposalRoom> NewProposalRoom(RoomsFactory f)
    {
        var burak = await f.ConsultantSignedIn();
        var projectId = await burak.CreateProject();
        var o1 = f.SeedOwner("one@example.com", "Ayse Owner");
        var o2 = f.SeedOwner("two@example.com", "Mehmet Owner");
        f.AddOwnerMember(projectId, o1);
        f.AddOwnerMember(projectId, o2);
        var d1 = await f.SignedIn(o1, "Phone/1.0");
        var d2 = await f.SignedIn(o2, "Laptop/1.0");
        var number = await burak.ActiveNumber(projectId);
        return new ProposalRoom(f, burak, projectId, number, o1, d1, o2, d2);
    }

    public static async Task SetMode(this ProposalRoom r, string mode)
    {
        var response = await AiModesTestSupport.SetAiMode(r.Burak, r.ProjectId, r.Number, mode);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // A person writes; returns the message's number in the conversation (its 1-based position
    // among all messages, the assistant's included).
    public static async Task<int> Says(this ProposalRoom r, Person who, string text)
    {
        r.F.Tick();
        var posted = await who.PostMessage(r.ProjectId, text);
        var all = await who.ReadAny(r.ProjectId, r.Number);
        return all.FindIndex(m => m.Id == posted.Id) + 1;
    }

    // ---- model answers ----

    public static object Add(string group, string en, params int[] messages) =>
        new { action = "add", group, text = new { en, tr = "TR " + en }, messages };

    public static object Reword(string statement, string group, string en, params int[] messages) =>
        new { action = "reword", statement, group, text = new { en, tr = "TR " + en }, messages };

    public static string Answer(params object[] proposals) => JsonSerializer.Serialize(new { proposals });

    public static string Fenced(string json) => "```json\n" + json + "\n```";

    // ---- asking, reading, deciding ----

    public static Task<HttpResponseMessage> Ask(this Person person, Guid projectId) =>
        person.Post(ProposalsUrl(projectId), new { });

    // Queues the model's answer, asks, expects 202, waits for the run and returns it with the
    // ready proposals.
    public static async Task<Finished> AskAndWait(this ProposalRoom r, string answer, Guid? ignoring = null)
    {
        r.F.QueueAnswer(answer);
        var ask = await r.Burak.Ask(r.ProjectId);
        Assert.Equal(HttpStatusCode.Accepted, ask.StatusCode);
        var asked = (await r.Burak.Json(ask)).GetProperty("run");
        var finished = await r.Burak.WaitForRun(r.ProjectId, ignoring);
        Assert.Equal(asked.GetProperty("id").GetGuid(), finished.RunId);
        return finished;
    }

    public static async Task<(JsonElement Run, List<JsonElement> Proposals)> ReadProposals(this Person burak, Guid projectId)
    {
        var response = await burak.Http.GetAsync(ProposalsUrl(projectId));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await burak.Json(response);
        return (json.GetProperty("run"), json.GetProperty("proposals").EnumerateArray().ToList());
    }

    // Polls the proposals route until the run (leaving out `ignoring`) is no longer queued or
    // drafting. Real time, about 10 seconds, then fails with what it last saw.
    public static async Task<Finished> WaitForRun(this Person burak, Guid projectId, Guid? ignoring = null)
    {
        var limit = Stopwatch.StartNew();
        var seen = "no run yet";
        while (limit.Elapsed < TimeSpan.FromSeconds(10))
        {
            var (run, proposals) = await burak.ReadProposals(projectId);
            if (run.ValueKind != JsonValueKind.Null && run.GetProperty("id").GetGuid() != ignoring)
            {
                var state = run.GetProperty("state").GetString()!;
                if (state is not ("queued" or "drafting")) return new Finished(run, proposals);
                seen = $"run still '{state}'";
            }
            await Task.Delay(50);
        }
        throw new Xunit.Sdk.XunitException($"No finished run appeared within 10 seconds of real time ({seen}).");
    }

    public static Task<HttpResponseMessage> Approve(this Person burak, Guid projectId, Guid proposalId, object? body = null) =>
        burak.Post(ProposalUrl(projectId, proposalId, "approve"), body ?? new { });

    public static Task<HttpResponseMessage> Reject(this Person burak, Guid projectId, Guid proposalId) =>
        burak.Post(ProposalUrl(projectId, proposalId, "reject"));

    // Approves and expects 200; returns the statement.
    public static async Task<JsonElement> ApproveOk(this Person burak, Guid projectId, Guid proposalId, object? body = null)
    {
        var response = await burak.Approve(projectId, proposalId, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await burak.Json(response);
    }

    public static Guid ProposalId(this JsonElement proposal) => proposal.GetProperty("id").GetGuid();

    public static List<JsonElement> SourcesOf(this JsonElement item) =>
        item.GetProperty("sources").EnumerateArray().ToList();

    // Everything an owner can read in the room, summary included, as raw text.
    public static async Task<string> OwnerEverything(this ProposalRoom r, Person owner)
    {
        var room = await owner.EverythingRead(r.ProjectId, r.Number);
        var summary = await owner.Http.GetStringAsync(SummaryTestSupport.SummaryUrl(r.ProjectId));
        return room + "\n" + summary;
    }
}

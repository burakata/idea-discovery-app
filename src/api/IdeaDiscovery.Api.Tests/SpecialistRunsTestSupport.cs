using System.Diagnostics;
using System.Net;
using System.Text.Json;
using static IdeaDiscovery.Api.Tests.SummaryProposalsTestSupport;

namespace IdeaDiscovery.Api.Tests;

// Helpers for the specialist run tests. They use only the public HTTP contract and the
// fake-model hook; nothing here names a type the feature adds.
public static class SpecialistRunsTestSupport
{
    public static string RunsUrl(Guid projectId) => $"/consultant/projects/{projectId}/agent-runs";

    public static Task<HttpResponseMessage> RequestRun(this Person person, Guid projectId, string role, string? topic = null) =>
        person.Post(RunsUrl(projectId), topic is null ? new { role } : new { role, topic });

    public static async Task<List<JsonElement>> ReadRuns(this Person person, Guid projectId)
    {
        var response = await person.Http.GetAsync(RunsUrl(projectId));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await person.Json(response)).GetProperty("runs").EnumerateArray().ToList();
    }

    // Asks for a run, expects 202, and returns the queued run.
    public static async Task<JsonElement> RequestOk(this Person person, Guid projectId, string role, string? topic = null)
    {
        var response = await person.RequestRun(projectId, role, topic);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return (await person.Json(response)).GetProperty("run");
    }

    // Polls the runs route until the run is no longer queued or drafting. Real time, about
    // 10 seconds, then fails with what it last saw.
    public static async Task<JsonElement> WaitForAgentRun(this Person burak, Guid projectId, Guid runId)
    {
        var limit = Stopwatch.StartNew();
        var seen = "run not listed yet";
        while (limit.Elapsed < TimeSpan.FromSeconds(10))
        {
            var run = (await burak.ReadRuns(projectId)).FirstOrDefault(x => x.GetProperty("id").GetGuid() == runId);
            if (run.ValueKind == JsonValueKind.Object)
            {
                var state = run.GetProperty("state").GetString()!;
                if (state is not ("queued" or "drafting")) return run;
                seen = $"run still '{state}'";
            }
            await Task.Delay(50);
        }
        throw new Xunit.Sdk.XunitException($"No finished run within 10 seconds of real time ({seen}).");
    }

    // A valid Clarity Reviewer answer citing the given message numbers as evidence.
    public static string ReviewerAnswer(string finding, params int[] evidence) => JsonSerializer.Serialize(new
    {
        finding,
        evidence = evidence.Select(n => new { message = n, point = "This line shows it." }).ToArray(),
        ambiguity = (object?)null,
        interviewerIssue = (string?)null,
        nextAction = new { kind = "none", text = (string?)null, language = (string?)null, when = "later" },
        why = "Because the messages say so.",
        caution = (string?)null,
    });

    public static string SpecialistAnswer(string explanation, string question) =>
        JsonSerializer.Serialize(new { explanation, question, language = "en" });
}

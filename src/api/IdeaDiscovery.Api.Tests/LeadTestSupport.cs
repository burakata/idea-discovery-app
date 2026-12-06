using System.Diagnostics;
using System.Net;
using System.Text.Json;
using IdeaDiscovery.Api.Lead;
using Microsoft.Extensions.DependencyInjection;
using static IdeaDiscovery.Api.Tests.ConversationsTestSupport;

namespace IdeaDiscovery.Api.Tests;

// Helpers for the Lead tests. They use only the public HTTP contract and the
// fake-provider hook.
public static class LeadTestSupport
{
    public sealed record Draft(
        Guid Id, int ConversationNumber, string State, string? Text, string? OriginalText,
        string Language, string Trigger, Guid? AnswersMessageId, bool Stale, string? FailureReason);

    // A message that may come from a person or from the assistant.
    public sealed record AnyMessage(
        Guid Id, string AuthorKind, Guid? AuthorId, string? AuthorName, string? AuthorRole,
        bool AuthorLeft, string Text, string Language, string TranslationJson);

    public static string DraftsUrl(Guid projectId) => $"/consultant/projects/{projectId}/drafts";

    public static string AskLeadUrl(Guid projectId, int number) =>
        $"/consultant/projects/{projectId}/conversations/{number}/lead";

    public static string ApproveUrl(Guid projectId, Guid draftId) =>
        $"/consultant/projects/{projectId}/drafts/{draftId}/approve";

    public static string RejectUrl(Guid projectId, Guid draftId) =>
        $"/consultant/projects/{projectId}/drafts/{draftId}/reject";

    public static string RedraftUrl(Guid projectId, Guid draftId) =>
        $"/consultant/projects/{projectId}/drafts/{draftId}/redraft";

    public static Draft ParseDraft(JsonElement d) => new(
        d.GetProperty("id").GetGuid(),
        d.GetProperty("conversationNumber").GetInt32(),
        d.GetProperty("state").GetString()!,
        NullableString(d, "text"),
        NullableString(d, "originalText"),
        d.GetProperty("language").GetString()!,
        d.GetProperty("trigger").GetString()!,
        d.GetProperty("answersMessageId").ValueKind == JsonValueKind.Null
            ? null
            : d.GetProperty("answersMessageId").GetGuid(),
        d.GetProperty("stale").GetBoolean(),
        NullableString(d, "failureReason"));

    public static AnyMessage ParseAnyMessage(JsonElement m) => new(
        m.GetProperty("id").GetGuid(),
        m.GetProperty("authorKind").GetString()!,
        m.GetProperty("authorId").ValueKind == JsonValueKind.Null ? null : m.GetProperty("authorId").GetGuid(),
        NullableString(m, "authorName"),
        NullableString(m, "authorRole"),
        m.GetProperty("authorLeft").GetBoolean(),
        m.GetProperty("text").GetString()!,
        m.GetProperty("language").GetString()!,
        m.GetProperty("translation").GetRawText());

    private static string? NullableString(JsonElement e, string name) =>
        e.GetProperty(name).ValueKind == JsonValueKind.Null ? null : e.GetProperty(name).GetString();

    // All drafts of the active conversation, newest first. Expects 200.
    public static async Task<List<Draft>> Drafts(this Person burak, Guid projectId)
    {
        var response = await burak.Http.GetAsync(DraftsUrl(projectId));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await burak.Json(response)).EnumerateArray().Select(ParseDraft).ToList();
    }

    // Reads a conversation's messages, people's and assistant's, oldest first.
    public static async Task<List<AnyMessage>> ReadAny(this Person person, Guid projectId, int number = 1)
    {
        var response = await person.Http.GetAsync(MessagesUrl(projectId, number));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await person.Json(response);
        return json.GetProperty("messages").EnumerateArray().Select(ParseAnyMessage).ToList();
    }

    // Everything an owner's screens read, as raw text: the project list, the
    // project, the conversation list, the messages and who they are.
    public static async Task<string> EverythingRead(this Person person, Guid projectId, int number = 1)
    {
        var urls = new[]
        {
            "/projects",
            $"/projects/{projectId}",
            ConversationsUrl(projectId),
            MessagesUrl(projectId, number),
            "/auth/me",
        };
        var bodies = new List<string>();
        foreach (var url in urls)
        {
            var response = await person.Http.GetAsync(url);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            bodies.Add(await response.Content.ReadAsStringAsync());
        }
        return string.Join("\n", bodies);
    }

    // Polls Burak's drafts route until the newest draft (leaving out the ones
    // in `ignoring`) exists and is no longer queued or drafting. Real time,
    // about 10 seconds, then fails with what it last saw.
    public static async Task<Draft> WaitForDraft(this Person burak, Guid projectId, params Guid[] ignoring)
    {
        var limit = Stopwatch.StartNew();
        string seen = "no draft yet";
        while (limit.Elapsed < TimeSpan.FromSeconds(10))
        {
            var newest = (await burak.Drafts(projectId)).FirstOrDefault(d => !ignoring.Contains(d.Id));
            if (newest is not null)
            {
                if (newest.State is not ("queued" or "drafting")) return newest;
                seen = $"newest draft {newest.Id} still '{newest.State}'";
            }
            await Task.Delay(50);
        }
        throw new Xunit.Sdk.XunitException(
            $"No finished draft appeared within 10 seconds of real time ({seen}).");
    }

    public static async Task<int> ActiveNumber(this Person person, Guid projectId) =>
        (await person.Conversations(projectId)).Single(c => c.State == "active").Number;

    // The fake model the app was started with.
    public static FakeLeadModel Fake(this RoomsFactory f) => f.Services.GetRequiredService<FakeLeadModel>();

    // Queues the answer for the next call to the model.
    public static FakeLeadModel QueueAnswer(this RoomsFactory f, string answer)
    {
        var fake = f.Fake();
        fake.Respond((_, _) => Task.FromResult(answer));
        return fake;
    }
}

using System.Net;
using System.Text.Json;
using IdeaDiscovery.Api.Lead;
using Microsoft.Extensions.DependencyInjection;
using static IdeaDiscovery.Api.Tests.ConversationsTestSupport;
using static IdeaDiscovery.Api.Tests.LeadHelpers;
using static IdeaDiscovery.Api.Tests.LeadTestSupport;

namespace IdeaDiscovery.Api.Tests;

// Helpers for the AI mode tests (AiModesA06A08Tests.cs). Public HTTP contract,
// the fake-provider hook and the audit table only.
public static class AiModesTestSupport
{
    // The two fields a draft gained in M2b, read apart from LeadTestSupport.ParseDraft.
    public sealed record DraftExtra(Guid? PublishedMessageId, string? Mode);

    public static string AiModeUrl(Guid projectId, int number) =>
        $"/consultant/projects/{projectId}/conversations/{number}/ai-mode";

    public static Task<HttpResponseMessage> SetAiMode(this Person person, Guid projectId, int number, string mode) =>
        person.Post(AiModeUrl(projectId, number), new { mode });

    // Sets the mode and expects 200 with the new mode echoed.
    public static async Task SetModeOk(this Room r, string mode)
    {
        var response = await r.Burak.SetAiMode(r.ProjectId, r.Number, mode);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await r.Burak.Json(response);
        Assert.Equal(r.Number, json.GetProperty("number").GetInt32());
        Assert.Equal(mode, json.GetProperty("aiMode").GetString());
    }

    // The raw conversation objects as a person reads them.
    public static async Task<List<JsonElement>> ConversationObjects(this Person person, Guid projectId)
    {
        var response = await person.Http.GetAsync(ConversationsUrl(projectId));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await person.Json(response)).EnumerateArray().ToList();
    }

    public static async Task<JsonElement> ConversationObject(this Person person, Guid projectId, int number) =>
        (await person.ConversationObjects(projectId)).Single(c => c.GetProperty("number").GetInt32() == number);

    public static async Task<string> ModeSeenByBurak(this Room r, int? number = null) =>
        (await r.Burak.ConversationObject(r.ProjectId, number ?? r.Number)).GetProperty("aiMode").GetString()!;

    public static async Task<DraftExtra> Extra(this Person burak, Guid projectId, Guid draftId)
    {
        var response = await burak.Http.GetAsync(DraftsUrl(projectId));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var d = (await burak.Json(response)).EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == draftId);
        var published = d.GetProperty("publishedMessageId");
        return new DraftExtra(
            published.ValueKind == JsonValueKind.Null ? null : published.GetGuid(),
            d.GetProperty("mode").GetString());
    }

    public static async Task<List<AnyMessage>> AssistantMessages(this Person person, Room r) =>
        (await person.ReadAny(r.ProjectId, r.Number)).Where(m => m.AuthorKind == "assistant").ToList();

    public static async Task AssertOwnersSeeAssistantMessages(this Room r, int count)
    {
        foreach (var owner in new[] { r.Owner1, r.Owner2 })
            Assert.Equal(count, (await owner.AssistantMessages(r)).Count);
    }

    // Owners read neither the texts nor anything but people's messages, by any read.
    public static async Task AssertOwnersSeeNothingOf(this Room r, params string[] hiddenTexts)
    {
        foreach (var owner in new[] { r.Owner1, r.Owner2 })
        {
            var page = await owner.Read(r.ProjectId, r.Number);
            var again = await owner.Read(r.ProjectId, r.Number, page.Cursor);
            var raw = await owner.EverythingRead(r.ProjectId, r.Number);
            var withCursor = await owner.Http.GetStringAsync(MessagesUrl(r.ProjectId, r.Number, page.Cursor));
            foreach (var hidden in hiddenTexts)
            {
                Assert.DoesNotContain(hidden, raw);
                Assert.DoesNotContain(hidden, withCursor);
                Assert.DoesNotContain(hidden, again.Messages.Select(m => m.Text));
            }
        }
    }

    public static FakeLeadModel FakeOf(this Room r) => r.Host.Services.GetRequiredService<FakeLeadModel>();

    // A model answer that waits until the test releases it.
    public sealed class Gate
    {
        private readonly TaskCompletionSource<string> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<string> Answer => _answer.Task;
        public void Release(string text) => _answer.TrySetResult(text);
    }

    public static Gate HoldNextAnswer(this Room r)
    {
        var gate = new Gate();
        r.FakeOf().Respond(async (_, ct) => await gate.Answer.WaitAsync(ct));
        return gate;
    }

    public static Task WaitForModelCalls(this Room r, int count) =>
        WaitUntil(() => r.FakeOf().Calls.Count >= count, $"{count} call(s) to the model");

    // Owner 1 posts one message (messages get distinct times).
    public static async Task<Message> OwnerSays(this Room r, string text)
    {
        r.F.Tick();
        return await r.Owner1.PostMessage(r.ProjectId, text);
    }

    // After a step that must have drafted nothing: put the conversation in review, let an
    // ordinary message through, and check that its draft is the only one ever made and the
    // model was called once. Drafts are made in order, so anything earlier would show.
    public static async Task AssertNothingWasDrafted(this Room r)
    {
        var before = r.FakeOf().Calls.Count;
        await r.SetModeOk("review");
        r.F.QueueAnswer("Sentinel question?");
        var sentinel = await r.OwnerSays("Sentinel message.");
        var draft = await r.Burak.WaitForDraft(r.ProjectId);
        var all = await r.Burak.Drafts(r.ProjectId);
        Assert.Equal(sentinel.Id, Assert.Single(all).AnswersMessageId);
        Assert.Equal(draft.Id, all[0].Id);
        Assert.Equal(before + 1, r.FakeOf().Calls.Count);
        await r.AssertOwnersSeeAssistantMessages(0);
    }
}

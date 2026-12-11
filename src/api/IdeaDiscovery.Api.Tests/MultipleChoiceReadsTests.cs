using System.Diagnostics;
using System.Net;
using System.Text.Json;
using static IdeaDiscovery.Api.Tests.AiModesTestSupport;
using static IdeaDiscovery.Api.Tests.ConversationsTestSupport;
using static IdeaDiscovery.Api.Tests.LeadHelpers;
using static IdeaDiscovery.Api.Tests.LeadTestSupport;

namespace IdeaDiscovery.Api.Tests;

// Multiple-choice questions: what polling clients receive, and which options a post carries.
public class MultipleChoiceReadsTests
{
    private const string Drafted =
        "How do customers get the meal?\n\n<options>\n" +
        "- en: They collect it | tr: Gelip alirlar\n" +
        "- en: It is taken to them | tr: Onlara goturulur\n" +
        "</options>";

    private static async Task<JsonElement> Read(Person p, Room r, string query = "") =>
        await p.Json(await p.Http.GetAsync(MessagesUrl(r.ProjectId, r.Number) + query));

    private static string?[] Kinds(JsonElement message) =>
        message.GetProperty("question").GetProperty("options").EnumerateArray()
            .Select(o => o.GetProperty("kind").GetString()).ToArray();

    private static async Task<Guid> Approve(Room r, object body)
    {
        r.F.QueueAnswer(Drafted);
        r.F.Tick();
        await r.Owner1.PostMessage(r.ProjectId, "We sell home-cooked food.");
        var draft = await r.Burak.WaitForDraft(r.ProjectId);
        var response = await r.Burak.Post(ApproveUrl(r.ProjectId, draft.Id), body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return ParseAnyMessage(await r.Burak.Json(response)).Id;
    }

    [Fact]
    public async Task A_cursor_read_updates_the_question_after_a_new_answer()
    {
        using var f = new RoomsFactory();
        var r = await LeadHelpers.NewRoom(f, f, ownerPrefix: "mr");
        var id = await Approve(r, new { });
        // The question's translation also puts it in `updated`: let it be stored, then move past it.
        var limit = Stopwatch.StartNew();
        while (!f.WithDb(db => db.MessageTranslations.Any(t => t.MessageId == id)))
        {
            Assert.True(limit.Elapsed < TimeSpan.FromSeconds(10), "The question was not translated.");
            await Task.Delay(25);
        }
        f.Clock.Advance(TimeSpan.FromMinutes(5));
        var first = await Read(r.Owner2, r);
        var after = "?after=" + first.GetProperty("cursor").GetString();
        Assert.Empty((await Read(r.Owner2, r, after)).GetProperty("updated").EnumerateArray());

        var option = first.GetProperty("messages").EnumerateArray().Single(m => m.GetProperty("id").GetGuid() == id)
            .GetProperty("question").GetProperty("options")[0].GetProperty("id").GetGuid();
        f.Tick();
        var answered = await r.Owner1.Post(MessagesUrl(r.ProjectId, r.Number), new { text = "They collect it", answersOption = option });
        Assert.Equal(HttpStatusCode.Created, answered.StatusCode);

        var updated = (await Read(r.Owner2, r, after)).GetProperty("updated").EnumerateArray()
            .Single(m => m.GetProperty("id").GetGuid() == id);
        var answer = Assert.Single(updated.GetProperty("question").GetProperty("answers").EnumerateArray());
        Assert.Equal(option, answer.GetProperty("optionId").GetGuid());
    }

    [Fact]
    public async Task An_automatic_post_carries_the_drafts_options()
    {
        using var f = new RoomsFactory();
        var r = await LeadHelpers.NewRoom(f, f, ownerPrefix: "mr");
        await r.SetModeOk("automatic");
        r.F.QueueAnswer(Drafted);
        await r.OwnerSays("We sell home-cooked food.");

        var limit = Stopwatch.StartNew();
        JsonElement posted = default;
        while (posted.ValueKind == JsonValueKind.Undefined)
        {
            Assert.True(limit.Elapsed < TimeSpan.FromSeconds(10), "Nothing was posted.");
            await Task.Delay(25);
            posted = (await Read(r.Owner2, r)).GetProperty("messages").EnumerateArray()
                .FirstOrDefault(m => m.GetProperty("authorKind").GetString() == "assistant");
        }
        Assert.Equal("How do customers get the meal?", posted.GetProperty("text").GetString());
        Assert.Equal(new[] { "given", "given", "somethingElse", "notDecided" }, Kinds(posted));
    }

    [Fact]
    public async Task Approving_without_options_keeps_the_drafts()
    {
        using var f = new RoomsFactory();
        var r = await LeadHelpers.NewRoom(f, f, ownerPrefix: "mr");
        var id = await Approve(r, new { text = "And how does the meal reach them?" });

        var message = (await Read(r.Owner2, r)).GetProperty("messages").EnumerateArray()
            .Single(m => m.GetProperty("id").GetGuid() == id);
        Assert.Equal(new[] { "given", "given", "somethingElse", "notDecided" }, Kinds(message));
        Assert.Equal("They collect it", message.GetProperty("question").GetProperty("options")[0]
            .GetProperty("text").GetProperty("en").GetString());
    }
}

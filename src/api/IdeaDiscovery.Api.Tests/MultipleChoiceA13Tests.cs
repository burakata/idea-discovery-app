using System.Net;
using System.Text.Json;
using static IdeaDiscovery.Api.Tests.ConversationsTestSupport;
using static IdeaDiscovery.Api.Tests.LeadHelpers;
using static IdeaDiscovery.Api.Tests.LeadTestSupport;
using static IdeaDiscovery.Api.Tests.SummaryTestSupport;

namespace IdeaDiscovery.Api.Tests;

// PRD §8 A13 (natural multiple choice) and R16, written against the Track C PR 3 contract
// before the feature exists. Raw JSON over HTTP only.
public class MultipleChoiceA13Tests
{
    private const string Question = "How does the stock reach your customers today?";

    private const string ThreeOptions =
        "<options>\n" +
        "- en: Collect from the cook | tr: Asciden alir\n" +
        "- en: Delivered to the door | tr: Kapiya getirilir\n" +
        "- en: Through a partner | tr: Bir ortak araciligiyla\n" +
        "</options>";

    private static string WithBlock(string block) => Question + "\n\n" + block;

    // A project with Burak and two owners; the first conversation is active.
    private static async Task<Room> NewRoom(RoomsFactory f) => await LeadHelpers.NewRoom(f, f, ownerPrefix: "mc");

    // Owner 1 posts, the fake answers `modelAnswer`, and the draft is approved with `approveBody`.
    // Returns the id of the published assistant message.
    private static async Task<Guid> PublishQuestion(
        Room r, string modelAnswer, object? approveBody = null, string ownerText = "We sell home-cooked food.")
    {
        var known = (await r.Burak.Drafts(r.ProjectId)).Select(d => d.Id).ToArray();
        r.F.QueueAnswer(modelAnswer);
        r.F.Tick();
        await r.Owner1.PostMessage(r.ProjectId, ownerText);
        var draft = await r.Burak.WaitForDraft(r.ProjectId, known);
        Assert.Equal("ready", draft.State);
        var approve = await r.Burak.Post(ApproveUrl(r.ProjectId, draft.Id), approveBody ?? new { });
        Assert.Equal(HttpStatusCode.Created, approve.StatusCode);
        r.F.Tick();
        return ParseAnyMessage(await r.Burak.Json(approve)).Id;
    }

    private static async Task<List<JsonElement>> RawMessages(Person p, Guid projectId, int number) =>
        (await p.Json(await p.Http.GetAsync(MessagesUrl(projectId, number)))).GetProperty("messages")
        .EnumerateArray().ToList();

    private static async Task<JsonElement> RawMessage(Person p, Guid projectId, int number, Guid id) =>
        (await RawMessages(p, projectId, number)).Single(m => m.GetProperty("id").GetGuid() == id);

    private static bool Has(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null;

    private static JsonElement[] Options(JsonElement message) =>
        message.GetProperty("question").GetProperty("options").EnumerateArray().ToArray();

    private static Guid OptionId(JsonElement message, string kind) =>
        Options(message).First(o => o.GetProperty("kind").GetString() == kind).GetProperty("id").GetGuid();

    private static Task<HttpResponseMessage> Answer(
        Person p, Guid projectId, int number, Guid optionId, string text) =>
        p.Post(MessagesUrl(projectId, number), new { text, answersOption = optionId });

    private static JsonElement[] Answers(JsonElement message) =>
        message.GetProperty("question").GetProperty("answers").EnumerateArray().ToArray();

    // ---- A13 ----

    [Fact]
    public async Task A13_Not_decided_is_saved_as_the_owners_message_and_is_not_a_decision()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var qId = await PublishQuestion(r, WithBlock(ThreeOptions));
        var summaryBefore = await r.Burak.Summary(r.ProjectId);

        foreach (var reader in new[] { r.Owner1, r.Owner2, r.Burak })
        {
            var q = await RawMessage(reader, r.ProjectId, r.Number, qId);
            Assert.Equal(Question, q.GetProperty("text").GetString()!.Trim());
            Assert.DoesNotContain("<options>", q.GetProperty("text").GetString());
            var options = Options(q);
            Assert.Equal(5, options.Length);
            Assert.Equal(new[] { "given", "given", "given", "somethingElse", "notDecided" },
                options.Select(o => o.GetProperty("kind").GetString()).ToArray());
            Assert.Equal("Collect from the cook", options[0].GetProperty("text").GetProperty("en").GetString());
            Assert.Equal("Kapiya getirilir", options[1].GetProperty("text").GetProperty("tr").GetString());
            Assert.Equal("Through a partner", options[2].GetProperty("text").GetProperty("en").GetString());
            Assert.False(Has(options[3], "text"));
            Assert.False(Has(options[4], "text"));
            Assert.Empty(Answers(q));
        }

        var notDecided = OptionId(await RawMessage(r.Owner2, r.ProjectId, r.Number, qId), "notDecided");
        r.F.Tick();
        var response = await Answer(r.Owner2, r.ProjectId, r.Number, notDecided, "Not decided\nWe have not thought about it.");
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var posted = await r.Owner2.Json(response);
        Assert.Equal("Not decided\nWe have not thought about it.", posted.GetProperty("text").GetString());
        Assert.Equal(notDecided, posted.GetProperty("answersOption").GetGuid());

        foreach (var reader in new[] { r.Owner1, r.Owner2, r.Burak })
        {
            var all = await RawMessages(reader, r.ProjectId, r.Number);
            var mine = all.Single(m => m.GetProperty("id").GetGuid() == posted.GetProperty("id").GetGuid());
            Assert.Equal(notDecided, mine.GetProperty("answersOption").GetGuid());
            Assert.Equal(r.Owner2Id, mine.GetProperty("authorId").GetGuid());
            var q = all.Single(m => m.GetProperty("id").GetGuid() == qId);
            var answer = Assert.Single(Answers(q));
            Assert.Equal(r.Owner2Id, answer.GetProperty("authorId").GetGuid());
            Assert.Equal("mc Mehmet", answer.GetProperty("authorName").GetString());
            Assert.Equal(notDecided, answer.GetProperty("optionId").GetGuid());
            Assert.Equal(posted.GetProperty("id").GetGuid(), answer.GetProperty("messageId").GetGuid());
        }

        // Not a decision: no statement, nothing confirmed, no reaction.
        var summaryAfter = await r.Burak.Summary(r.ProjectId);
        Assert.Equal(summaryBefore.Count, summaryAfter.Count);
        Assert.Empty(summaryAfter.Where(s => s.Group() == "confirmed"));
        Assert.Empty(summaryAfter.SelectMany(s => s.Reactions()));

        // The answer triggered a new draft for Burak; nothing was approved by it.
        var drafts = await r.Burak.Drafts(r.ProjectId);
        Assert.Single(drafts, d => d.State == "approved");
        Assert.Single(await r.Owner1.ReadAny(r.ProjectId, r.Number), m => m.AuthorKind == "assistant");
    }

    // ---- malformed blocks ----

    [Theory]
    [InlineData("six")]
    [InlineData("missingLanguage")]
    public async Task A13_a_malformed_block_becomes_a_plain_question(string kind)
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var block = kind == "six"
            ? "<options>\n" + string.Join("\n", Enumerable.Range(1, 6).Select(i => $"- en: Choice {i} | tr: Secenek {i}")) + "\n</options>"
            : "<options>\n- en: Collect from the cook\n- en: Delivered to the door | tr: Kapiya getirilir\n</options>";

        var id = await PublishQuestion(r, WithBlock(block));

        foreach (var reader in new[] { r.Owner1, r.Burak })
        {
            var m = await RawMessage(reader, r.ProjectId, r.Number, id);
            Assert.False(Has(m, "question"));
            var text = m.GetProperty("text").GetString()!;
            Assert.Equal(Question, text.Trim());
            Assert.DoesNotContain("<options>", text);
            Assert.DoesNotContain("- en:", text);
        }
    }

    // ---- Burak's approval ----

    [Fact]
    public async Task A13_approving_with_null_options_publishes_a_plain_question()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var drafted = WithBlock(ThreeOptions);

        r.F.QueueAnswer(drafted);
        await r.Owner1.PostMessage(r.ProjectId, "We sell home-cooked food.");
        var draft = await r.Burak.WaitForDraft(r.ProjectId);
        var read = await r.Burak.Http.GetStringAsync(DraftsUrl(r.ProjectId));
        Assert.Contains("\"options\"", read);

        var approve = await r.Burak.Post(ApproveUrl(r.ProjectId, draft.Id), new { options = (object?)null });
        Assert.Equal(HttpStatusCode.Created, approve.StatusCode);
        var id = ParseAnyMessage(await r.Burak.Json(approve)).Id;

        var m = await RawMessage(r.Owner1, r.ProjectId, r.Number, id);
        Assert.False(Has(m, "question"));
        Assert.DoesNotContain("<options>", m.GetProperty("text").GetString());
    }

    [Fact]
    public async Task A13_approving_with_edited_options_publishes_those_options()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var edited = new object[]
        {
            new { en = "Pick-up only", tr = "Sadece gel-al" },
            new { en = "Delivery only", tr = "Sadece teslimat" },
        };

        var id = await PublishQuestion(r, WithBlock(ThreeOptions), new { options = edited });

        var m = await RawMessage(r.Owner2, r.ProjectId, r.Number, id);
        var options = Options(m);
        Assert.Equal(4, options.Length);
        Assert.Equal("Pick-up only", options[0].GetProperty("text").GetProperty("en").GetString());
        Assert.Equal("Sadece teslimat", options[1].GetProperty("text").GetProperty("tr").GetString());
        Assert.Equal("somethingElse", options[2].GetProperty("kind").GetString());
        Assert.Equal("notDecided", options[3].GetProperty("kind").GetString());
        Assert.DoesNotContain("Collect from the cook", m.GetRawText());
    }

    // ---- refusals ----

    [Fact]
    public async Task A13_an_option_from_another_project_or_conversation_is_refused_and_leaks_nothing()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var qA = await PublishQuestion(r, WithBlock(ThreeOptions));
        var optionA = OptionId(await RawMessage(r.Owner1, r.ProjectId, r.Number, qA), "notDecided");

        // A second project that owner 1 is also in, with its own question.
        var otherId = await r.Burak.CreateProject("Another idea");
        f.AddOwnerMember(otherId, r.Owner1Id);
        var other = new Room(r.Host, f, r.Burak, otherId, await r.Burak.ActiveNumber(otherId),
            r.Owner1Id, r.Owner1, r.Owner2Id, r.Owner2);
        var qB = await PublishQuestion(other, WithBlock(ThreeOptions));
        var optionB = OptionId(await RawMessage(r.Owner1, otherId, other.Number, qB), "notDecided");

        var wrongProject = await Answer(r.Owner1, otherId, other.Number, optionA, "Not decided");
        Assert.Equal(HttpStatusCode.BadRequest, wrongProject.StatusCode);
        var wrongProject2 = await Answer(r.Owner1, r.ProjectId, r.Number, optionB, "Not decided");
        Assert.Equal(HttpStatusCode.BadRequest, wrongProject2.StatusCode);
        Assert.Empty(Answers(await RawMessage(r.Owner1, r.ProjectId, r.Number, qA)));
        Assert.Empty(Answers(await RawMessage(r.Owner1, otherId, other.Number, qB)));
        Assert.DoesNotContain("answersOption",
            await r.Owner1.Http.GetStringAsync(MessagesUrl(otherId, other.Number)));

        // A made-up id is refused the same way.
        var unknown = await Answer(r.Owner1, r.ProjectId, r.Number, Guid.NewGuid(), "Not decided");
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);

        // Finish conversation 1, start 2: its option is not valid in 2, and 1 takes no more answers.
        var finish = await r.Burak.Post(FinishUrl(r.ProjectId));
        Assert.True(finish.IsSuccessStatusCode);
        await r.Burak.StartConversation(r.ProjectId);
        var second = await r.Burak.ActiveNumber(r.ProjectId);
        Assert.NotEqual(r.Number, second);

        var crossConversation = await Answer(r.Owner1, r.ProjectId, second, optionA, "Not decided");
        Assert.Equal(HttpStatusCode.BadRequest, crossConversation.StatusCode);
        var finished = await Answer(r.Owner1, r.ProjectId, r.Number, optionA, "Not decided");
        Assert.Equal(HttpStatusCode.Conflict, finished.StatusCode);
        Assert.Empty(Answers(await RawMessage(r.Owner1, r.ProjectId, r.Number, qA)));
    }

    // ---- answers per person ----

    [Fact]
    public async Task A13_a_second_answer_replaces_the_first_in_the_list_and_there_are_no_counts()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var qId = await PublishQuestion(r, WithBlock(ThreeOptions));
        var q = await RawMessage(r.Owner1, r.ProjectId, r.Number, qId);
        var first = Options(q)[0].GetProperty("id").GetGuid();
        var second = Options(q)[1].GetProperty("id").GetGuid();
        var notDecided = OptionId(q, "notDecided");

        r.F.Tick();
        Assert.Equal(HttpStatusCode.Created, (await Answer(r.Owner1, r.ProjectId, r.Number, first, "Collect from the cook")).StatusCode);
        r.F.Tick();
        Assert.Equal(HttpStatusCode.Created, (await Answer(r.Owner2, r.ProjectId, r.Number, notDecided, "Not decided")).StatusCode);
        r.F.Tick();
        var again = await Answer(r.Owner1, r.ProjectId, r.Number, second, "Delivered to the door");
        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
        var againId = (await r.Owner1.Json(again)).GetProperty("id").GetGuid();

        var read = await r.Owner2.Http.GetStringAsync(MessagesUrl(r.ProjectId, r.Number));
        Assert.DoesNotContain("count", read, StringComparison.OrdinalIgnoreCase);

        var answers = Answers(await RawMessage(r.Owner2, r.ProjectId, r.Number, qId));
        Assert.Equal(2, answers.Length);
        // Oldest first: owner 2's answer is older than owner 1's newest.
        Assert.Equal("mc Mehmet", answers[0].GetProperty("authorName").GetString());
        Assert.Equal(notDecided, answers[0].GetProperty("optionId").GetGuid());
        Assert.Equal("mc Ayse", answers[1].GetProperty("authorName").GetString());
        Assert.Equal(second, answers[1].GetProperty("optionId").GetGuid());
        Assert.Equal(againId, answers[1].GetProperty("messageId").GetGuid());
        Assert.DoesNotContain(first.ToString(), answers.Select(a => a.GetRawText()).Aggregate("", (x, y) => x + y));
    }

    // ---- the Lead's context ----

    [Fact]
    public async Task A13_the_Leads_next_request_lists_the_options_and_marks_the_answer_as_not_decided()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var qId = await PublishQuestion(r, WithBlock(ThreeOptions));
        var notDecided = OptionId(await RawMessage(r.Owner1, r.ProjectId, r.Number, qId), "notDecided");
        var before = (await r.Burak.Drafts(r.ProjectId)).Select(d => d.Id).ToArray();

        var fake = f.QueueAnswer("Thank you. What would help you decide?");
        r.F.Tick();
        Assert.Equal(HttpStatusCode.Created,
            (await Answer(r.Owner1, r.ProjectId, r.Number, notDecided, "Not decided\nZQX-NOTE-9921")).StatusCode);
        await r.Burak.WaitForDraft(r.ProjectId, before);

        var context = fake.Calls.Last().Context;
        Assert.Contains("Collect from the cook", context);
        Assert.Contains("Delivered to the door", context);
        Assert.Contains("Through a partner", context);
        Assert.Contains("ZQX-NOTE-9921", context);
        Assert.Contains("not decided", context, StringComparison.OrdinalIgnoreCase);
    }
}

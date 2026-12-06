using System.Net;
using static IdeaDiscovery.Api.Tests.ConversationsTestSupport;
using static IdeaDiscovery.Api.Tests.LeadTestSupport;

namespace IdeaDiscovery.Api.Tests;

// PRD §8 A05 (review mode) and A12 (no endless questions) for the Lead,
// written against the contract before the feature exists.
public class LeadA05A12Tests
{
    private const string Marker = "ZQX-MODEL-TEXT-7431";

    private sealed record Room(
        RoomsFactory F, Person Burak, Guid ProjectId, int Number,
        Guid Owner1Id, Person Owner1, Guid Owner2Id, Person Owner2);

    private static async Task<Room> NewRoom(RoomsFactory f)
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
        return new Room(f, burak, projectId, number, o1, d1, o2, d2);
    }

    // Messages get distinct creation times, so ordering does not depend on how
    // an implementation breaks ties.
    private static void Tick(RoomsFactory f) => f.Clock.Advance(TimeSpan.FromSeconds(1));

    // Owner 1 posts and the fake answers `answer`; returns the finished draft.
    private static async Task<(Message Posted, Draft Draft)> OwnerPostsAndFakeAnswers(
        Room r, string answer, string text = "We want to move stock faster.")
    {
        r.F.QueueAnswer(answer);
        Tick(r.F);
        var posted = await r.Owner1.PostMessage(r.ProjectId, text);
        var draft = await r.Burak.WaitForDraft(r.ProjectId);
        return (posted, draft);
    }

    private static async Task AssertOwnersSeeOnlyPeople(Room r, params string[] hiddenTexts)
    {
        foreach (var owner in new[] { r.Owner1, r.Owner2 })
        {
            var messages = await owner.ReadAny(r.ProjectId, r.Number);
            Assert.All(messages, m => Assert.Equal("person", m.AuthorKind));
            var everything = await owner.EverythingRead(r.ProjectId, r.Number);
            foreach (var hidden in hiddenTexts) Assert.DoesNotContain(hidden, everything);
        }
    }

    private static async Task AssertOwnersSeeAssistantMessages(Room r, int count)
    {
        foreach (var owner in new[] { r.Owner1, r.Owner2 })
        {
            var messages = await owner.ReadAny(r.ProjectId, r.Number);
            Assert.Equal(count, messages.Count(m => m.AuthorKind == "assistant"));
        }
    }

    // ---- A05 ----

    [Fact]
    public async Task A05_owners_see_no_ai_text_until_Burak_approves_and_approval_publishes_his_edit_once()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var modelText = $"Thank you both. {Marker} Who moves the stock today?";
        const string edited = "Thank you both. Who moves the stock around today?";

        var (posted, draft) = await OwnerPostsAndFakeAnswers(r, modelText);

        Assert.Equal("ready", draft.State);
        Assert.Equal(modelText, draft.Text);
        Assert.Equal(modelText, draft.OriginalText);
        Assert.Equal("owner_message", draft.Trigger);
        Assert.Equal(posted.Id, draft.AnswersMessageId);
        Assert.False(draft.Stale);
        Assert.Equal("en", draft.Language);
        Assert.Equal(r.Number, draft.ConversationNumber);

        // While it is ready, nothing of it reaches either owner.
        await AssertOwnersSeeOnlyPeople(r, Marker);
        foreach (var owner in new[] { r.Owner1, r.Owner2 })
        {
            var messages = await owner.ReadAny(r.ProjectId, r.Number);
            var only = Assert.Single(messages);
            Assert.Equal(posted.Id, only.Id);
            Assert.Equal("person", only.AuthorKind);
        }

        var approve = await r.Burak.Post(ApproveUrl(r.ProjectId, draft.Id), new { text = edited });
        Assert.Equal(HttpStatusCode.Created, approve.StatusCode);
        var published = ParseAnyMessage(await r.Burak.Json(approve));
        Assert.Equal("assistant", published.AuthorKind);
        Assert.Equal(edited, published.Text);

        foreach (var owner in new[] { r.Owner1, r.Owner2 })
        {
            var messages = await owner.ReadAny(r.ProjectId, r.Number);
            Assert.Equal(2, messages.Count);
            Assert.Equal("person", messages[0].AuthorKind);
            var ai = Assert.Single(messages, m => m.AuthorKind == "assistant");
            Assert.Equal(published.Id, ai.Id);
            Assert.Null(ai.AuthorId);
            Assert.Null(ai.AuthorName);
            Assert.Null(ai.AuthorRole);
            Assert.False(ai.AuthorLeft);
            Assert.Equal(edited, ai.Text);
            Assert.Equal("en", ai.Language);
            Assert.Equal("null", ai.TranslationJson);
            Assert.DoesNotContain(Marker, await owner.EverythingRead(r.ProjectId, r.Number));
        }

        var after = Assert.Single(await r.Burak.Drafts(r.ProjectId), d => d.Id == draft.Id);
        Assert.Equal("approved", after.State);
        Assert.Equal(edited, after.Text);
        Assert.Equal(modelText, after.OriginalText);

        // A second approval is refused and publishes nothing more.
        var again = await r.Burak.Post(ApproveUrl(r.ProjectId, draft.Id), new { text = edited });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("draft_not_ready", await r.Burak.ErrorCode(again));
        await AssertOwnersSeeAssistantMessages(r, 1);
    }

    [Fact]
    public async Task A05_owners_are_refused_on_every_draft_route_and_nothing_is_published()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var (_, draft) = await OwnerPostsAndFakeAnswers(r, $"A private proposal. {Marker}");
        Assert.Equal("ready", draft.State);

        var signedOut = f.NewPerson();
        foreach (var (person, expected) in new[]
                 {
                     (r.Owner1, HttpStatusCode.Forbidden),
                     (r.Owner2, HttpStatusCode.Forbidden),
                     (signedOut, HttpStatusCode.Unauthorized),
                 })
        {
            var read = await person.Http.GetAsync(DraftsUrl(r.ProjectId));
            Assert.Equal(expected, read.StatusCode);
            Assert.DoesNotContain(Marker, await read.Content.ReadAsStringAsync());

            var posts = new[]
            {
                await person.Post(AskLeadUrl(r.ProjectId, r.Number)),
                await person.Post(ApproveUrl(r.ProjectId, draft.Id), new { text = "Published by an owner." }),
                await person.Post(RejectUrl(r.ProjectId, draft.Id)),
                await person.Post(RedraftUrl(r.ProjectId, draft.Id)),
            };
            foreach (var response in posts)
            {
                Assert.Equal(expected, response.StatusCode);
                Assert.DoesNotContain(Marker, await response.Content.ReadAsStringAsync());
            }
        }

        // Still ready, still unpublished.
        var still = Assert.Single(await r.Burak.Drafts(r.ProjectId));
        Assert.Equal(draft.Id, still.Id);
        Assert.Equal("ready", still.State);
        await AssertOwnersSeeOnlyPeople(r, Marker, "Published by an owner.");
    }

    [Fact]
    public async Task A05_a_draft_is_not_reachable_under_another_projects_id()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var otherProject = await r.Burak.CreateProject("Another idea");
        var (_, draft) = await OwnerPostsAndFakeAnswers(r, $"Proposal. {Marker}");

        var approve = await r.Burak.Post(ApproveUrl(otherProject, draft.Id), new { text = "Hello." });
        var reject = await r.Burak.Post(RejectUrl(otherProject, draft.Id));
        var redraft = await r.Burak.Post(RedraftUrl(otherProject, draft.Id));
        Assert.Equal(HttpStatusCode.NotFound, approve.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, reject.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, redraft.StatusCode);

        Assert.Empty(await r.Burak.Drafts(otherProject));
        var still = Assert.Single(await r.Burak.Drafts(r.ProjectId));
        Assert.Equal("ready", still.State);
        await AssertOwnersSeeAssistantMessages(r, 0);
    }

    [Fact]
    public async Task A05_a_Turkish_owners_message_gets_a_Turkish_draft()
    {
        using var f = new RoomsFactory();
        var burak = await f.ConsultantSignedIn();
        var projectId = await burak.CreateProject();
        var owner = f.SeedOwner("tr@example.com", "Elif Sahip");
        f.AddOwnerMember(projectId, owner);
        f.WithDb(db =>
        {
            db.Users.Single(u => u.Id == owner).UiLanguage = "tr";
            db.SaveChanges();
            return 0;
        });
        var person = await f.SignedIn(owner);
        var fake = f.QueueAnswer($"Tesekkurler. {Marker} Stoku bugun kim tasiyor?");

        Tick(f);
        await person.PostMessage(projectId, "Stoku daha hizli tasimak istiyoruz.");
        var draft = await burak.WaitForDraft(projectId);

        Assert.Equal("ready", draft.State);
        Assert.Equal("tr", draft.Language);
        Assert.Equal("tr", Assert.Single(fake.Calls).Language);
    }

    [Fact]
    public async Task A05_approving_without_text_publishes_the_models_text_unchanged()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var modelText = "Thank you. Who moves the stock today?";
        var (_, draft) = await OwnerPostsAndFakeAnswers(r, modelText);

        var approve = await r.Burak.Post(ApproveUrl(r.ProjectId, draft.Id), new { });
        Assert.Equal(HttpStatusCode.Created, approve.StatusCode);
        Assert.Equal(modelText, ParseAnyMessage(await r.Burak.Json(approve)).Text);

        foreach (var owner in new[] { r.Owner1, r.Owner2 })
        {
            var ai = Assert.Single(await owner.ReadAny(r.ProjectId, r.Number), m => m.AuthorKind == "assistant");
            Assert.Equal(modelText, ai.Text);
        }
        var after = Assert.Single(await r.Burak.Drafts(r.ProjectId));
        Assert.Equal("approved", after.State);
        Assert.Equal(modelText, after.Text);
    }

    [Theory]
    [InlineData("   \t ")]
    [InlineData("TOO_LONG")]
    [InlineData("Hello\u0001there")]
    public async Task A05_approving_with_invalid_text_is_refused_and_publishes_nothing(string text)
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var (_, draft) = await OwnerPostsAndFakeAnswers(r, $"Proposal. {Marker}");
        if (text == "TOO_LONG") text = new string('a', 4001);

        var approve = await r.Burak.Post(ApproveUrl(r.ProjectId, draft.Id), new { text });
        Assert.Equal(HttpStatusCode.BadRequest, approve.StatusCode);
        Assert.Equal("invalid_request", await r.Burak.ErrorCode(approve));

        var still = Assert.Single(await r.Burak.Drafts(r.ProjectId));
        Assert.Equal("ready", still.State);
        await AssertOwnersSeeOnlyPeople(r, Marker);
        await AssertOwnersSeeAssistantMessages(r, 0);
    }

    [Fact]
    public async Task A05_a_rejected_draft_cannot_be_approved_and_owners_never_see_its_text()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var (_, draft) = await OwnerPostsAndFakeAnswers(r, $"Proposal. {Marker}");

        var reject = await r.Burak.Post(RejectUrl(r.ProjectId, draft.Id));
        Assert.Equal(HttpStatusCode.NoContent, reject.StatusCode);

        var approve = await r.Burak.Post(ApproveUrl(r.ProjectId, draft.Id), new { });
        Assert.Equal(HttpStatusCode.Conflict, approve.StatusCode);
        Assert.Equal("draft_not_ready", await r.Burak.ErrorCode(approve));

        var after = Assert.Single(await r.Burak.Drafts(r.ProjectId));
        Assert.Equal("rejected", after.State);
        await AssertOwnersSeeOnlyPeople(r, Marker);
        await AssertOwnersSeeAssistantMessages(r, 0);
    }

    // ---- A12 ----

    [Fact]
    public async Task A12_with_a_question_still_unanswered_the_AI_can_return_no_message()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        const string question = "Who unloads the van today?";

        var (_, first) = await OwnerPostsAndFakeAnswers(r, question);
        Assert.Equal("ready", first.State);
        var approved = await r.Burak.Post(ApproveUrl(r.ProjectId, first.Id), new { });
        Assert.Equal(HttpStatusCode.Created, approved.StatusCode);
        await AssertOwnersSeeAssistantMessages(r, 1);

        // Owner 2 replies without answering it; the model holds back.
        var fake = f.QueueAnswer("NO_PUBLIC_REPLY");
        Tick(f);
        await r.Owner2.PostMessage(r.ProjectId, "We mostly just run it as always.");
        var second = await r.Burak.WaitForDraft(r.ProjectId, first.Id);

        Assert.Equal("no_reply", second.State);
        Assert.Equal("owner_message", second.Trigger);
        await AssertOwnersSeeAssistantMessages(r, 1);

        var approve = await r.Burak.Post(ApproveUrl(r.ProjectId, second.Id), new { });
        Assert.Equal(HttpStatusCode.Conflict, approve.StatusCode);
        Assert.Equal("draft_not_ready", await r.Burak.ErrorCode(approve));
        await AssertOwnersSeeAssistantMessages(r, 1);

        // The Lead could see the pending question.
        Assert.Contains(question, fake.Calls.Last().Context);
    }

    [Fact]
    public async Task A12_the_token_inside_other_text_still_means_no_reply()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        const string leaked = "Another question: how many vans do you run?";

        var (_, draft) = await OwnerPostsAndFakeAnswers(r, $"{leaked} NO_PUBLIC_REPLY");

        Assert.Equal("no_reply", draft.State);
        await AssertOwnersSeeOnlyPeople(r, leaked, "NO_PUBLIC_REPLY");
        await AssertOwnersSeeAssistantMessages(r, 0);

        var approve = await r.Burak.Post(ApproveUrl(r.ProjectId, draft.Id), new { text = leaked });
        Assert.Equal(HttpStatusCode.Conflict, approve.StatusCode);
        Assert.Equal("draft_not_ready", await r.Burak.ErrorCode(approve));
        await AssertOwnersSeeAssistantMessages(r, 0);
        await AssertOwnersSeeOnlyPeople(r, leaked, "NO_PUBLIC_REPLY");
    }

    [Fact]
    public async Task A12_when_Burak_asks_the_Lead_and_it_holds_back_nothing_is_posted()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        f.QueueAnswer("NO_PUBLIC_REPLY");

        var ask = await r.Burak.Post(AskLeadUrl(r.ProjectId, r.Number));
        Assert.Equal(HttpStatusCode.Accepted, ask.StatusCode);
        var queued = ParseDraft(await r.Burak.Json(ask));
        Assert.Equal("queued", queued.State);
        Assert.Equal("consultant", queued.Trigger);
        Assert.Null(queued.AnswersMessageId);

        var draft = await r.Burak.WaitForDraft(r.ProjectId);
        Assert.Equal(queued.Id, draft.Id);
        Assert.Equal("no_reply", draft.State);
        await AssertOwnersSeeAssistantMessages(r, 0);
        await AssertOwnersSeeOnlyPeople(r, "NO_PUBLIC_REPLY");
    }

    [Fact]
    public async Task A12_while_a_draft_is_open_Burak_cannot_ask_for_another()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f);
        var (_, draft) = await OwnerPostsAndFakeAnswers(r, "Who unloads the van today?");
        Assert.Equal("ready", draft.State);

        var ask = await r.Burak.Post(AskLeadUrl(r.ProjectId, r.Number));
        Assert.Equal(HttpStatusCode.Conflict, ask.StatusCode);
        Assert.Equal("draft_open", await r.Burak.ErrorCode(ask));
        Assert.Single(await r.Burak.Drafts(r.ProjectId));
    }
}

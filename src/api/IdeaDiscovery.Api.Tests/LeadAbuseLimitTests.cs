using System.Net;
using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Lead;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using static IdeaDiscovery.Api.Tests.AiModesTestSupport;
using static IdeaDiscovery.Api.Tests.ConversationsTestSupport;
using static IdeaDiscovery.Api.Tests.LeadHelpers;
using static IdeaDiscovery.Api.Tests.LeadTestSupport;
using static IdeaDiscovery.Api.Tests.TranslationTestSupport;

namespace IdeaDiscovery.Api.Tests;

// The per-person limit on drafts a person triggers, and a chat draft cut off at max_tokens.
public class LeadAbuseLimitTests
{
    private static async Task<Draft> OwnerPostsAndWaits(Room r, Person owner, string text, params Guid[] ignoring)
    {
        r.F.Tick();
        await owner.PostMessage(r.ProjectId, text);
        return await r.Burak.WaitForDraft(r.ProjectId, ignoring);
    }

    private static async Task Reject(Room r, Draft draft) =>
        Assert.Equal(HttpStatusCode.NoContent, (await r.Burak.Post(RejectUrl(r.ProjectId, draft.Id))).StatusCode);

    private static async Task<(Room Room, List<Guid> Seen)> RoomAtTheLimit(RoomsFactory f, int limit)
    {
        var host = f.WithWebHostBuilder(b => b.UseSetting("Ai:MaxLeadCallsPerPersonPerHour", limit.ToString()));
        var r = await NewRoom(host, f);
        var seen = new List<Guid>();
        for (var i = 0; i < limit; i++)
        {
            var draft = await OwnerPostsAndWaits(r, r.Owner1, $"Message {i}.", seen.ToArray());
            Assert.Equal("ready", draft.State);
            await Reject(r, draft);
            seen.Add(draft.Id);
        }
        return (r, seen);
    }

    [Fact]
    public async Task An_owner_over_the_person_limit_gets_a_failed_cap_reached_draft_and_no_model_call_while_another_owner_is_served()
    {
        using var f = new RoomsFactory();
        var (r, seen) = await RoomAtTheLimit(f, 2);
        var fake = r.FakeOf();

        var capped = await OwnerPostsAndWaits(r, r.Owner1, "One message too many.", seen.ToArray());

        Assert.Equal("failed", capped.State);
        Assert.Equal("cap_reached", capped.FailureReason);
        Assert.Equal(2, fake.Calls.Count);
        Assert.Contains("One message too many.", (await r.Owner2.ReadAny(r.ProjectId, r.Number)).Select(m => m.Text));
        await r.AssertOwnersSeeAssistantMessages(0);
        seen.Add(capped.Id);

        var other = await OwnerPostsAndWaits(r, r.Owner2, "I am the other owner.", seen.ToArray());
        Assert.Equal("ready", other.State);
        Assert.Equal(3, fake.Calls.Count);
    }

    [Fact]
    public async Task Drafts_older_than_an_hour_do_not_count_towards_the_person_limit()
    {
        using var f = new RoomsFactory();
        var (r, seen) = await RoomAtTheLimit(f, 2);

        f.Clock.Advance(TimeSpan.FromMinutes(61));
        var later = await OwnerPostsAndWaits(r, r.Owner1, "Back after the wait.", seen.ToArray());

        Assert.Equal("ready", later.State);
        Assert.Equal(3, r.FakeOf().Calls.Count);
    }

    [Fact]
    public async Task A_draft_refused_for_the_person_limit_does_not_count_towards_it()
    {
        using var f = new RoomsFactory();
        var (r, seen) = await RoomAtTheLimit(f, 1);

        f.Clock.Advance(TimeSpan.FromMinutes(40));
        var refused = await OwnerPostsAndWaits(r, r.Owner1, "Too soon.", seen.ToArray());
        Assert.Equal("cap_reached", refused.FailureReason);
        seen.Add(refused.Id);

        // The first draft is now outside the window; the refused one is inside it.
        f.Clock.Advance(TimeSpan.FromMinutes(30));
        var allowed = await OwnerPostsAndWaits(r, r.Owner1, "Now it is fine.", seen.ToArray());
        Assert.Equal("ready", allowed.State);
        Assert.Equal(2, r.FakeOf().Calls.Count);
    }

    [Fact]
    public async Task Burak_is_not_limited_by_the_person_limit_for_mentions_and_asks_beyond_the_limit()
    {
        using var f = new RoomsFactory();
        var (r, seen) = await RoomAtTheLimit(f, 2);

        // Four of Burak's @Lead mentions and two asks, more than the limit of two: all served.
        for (var i = 0; i < 6; i++)
        {
            Draft draft;
            if (i < 4) draft = await OwnerPostsAndWaits(r, r.Burak, $"@Lead what do you make of this? ({i})", seen.ToArray());
            else
            {
                r.F.Tick();
                Assert.Equal(HttpStatusCode.Accepted, (await r.Burak.Post(AskLeadUrl(r.ProjectId, r.Number))).StatusCode);
                draft = await r.Burak.WaitForDraft(r.ProjectId, seen.ToArray());
            }
            Assert.Equal("ready", draft.State);
            Assert.Null(draft.FailureReason);
            await Reject(r, draft);
            seen.Add(draft.Id);
        }
        Assert.Equal(8, r.FakeOf().Calls.Count);
    }

    [Fact]
    public async Task Burak_redrafting_an_owners_draft_does_not_count_against_that_owner()
    {
        using var f = new RoomsFactory();
        var host = f.WithWebHostBuilder(b => b.UseSetting("Ai:MaxLeadCallsPerPersonPerHour", "2"));
        var r = await NewRoom(host, f);
        // A failed draft is what Burak redrafts.
        r.FakeOf().Respond((_, _) => Task.FromException<string>(new LeadModelException("error")));
        var first = await OwnerPostsAndWaits(r, r.Owner1, "My first message.");
        Assert.Equal("failed", first.State);
        r.FakeOf().Respond((_, _) => Task.FromResult("A question?"));

        r.F.Tick();
        Assert.Equal(HttpStatusCode.Accepted, (await r.Burak.Post(RedraftUrl(r.ProjectId, first.Id))).StatusCode);
        var redrafted = await r.Burak.WaitForDraft(r.ProjectId, first.Id);
        Assert.Equal("ready", redrafted.State);
        await Reject(r, redrafted);

        // One draft of the owner's own and one redraft: only the first counts, so a second message is served.
        var next = await OwnerPostsAndWaits(r, r.Owner1, "My second message.", first.Id, redrafted.Id);
        Assert.Equal("ready", next.State);
        Assert.Null(next.FailureReason);
    }

    [Fact]
    public async Task A_translation_cut_off_at_max_tokens_is_final_and_not_tried_again()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f, f);
        f.SetLanguage(r.Owner2Id, "tr");
        var fake = f.TranslationFake();
        for (var i = 0; i < 3; i++) fake.Respond((_, _) => Task.FromException<string>(new LeadModelException("max_tokens")));

        f.Tick();
        await r.Owner1.PostMessage(r.ProjectId, "We move pallets by hand.");
        await WaitUntil(() => f.Translations().Count == 1, "the first attempt");

        var row = Assert.Single(f.Translations());
        Assert.Equal(("max_tokens", 1), (row.FailureReason, row.Attempts));
        f.Clock.Advance(TimeSpan.FromHours(2));
        f.WakeTranslations();
        await Task.Delay(TimeSpan.FromMilliseconds(500));
        Assert.Single(fake.Calls);
        Assert.Equal(TranslationState.Failed, Assert.Single(f.Translations()).State);
    }

    [Fact]
    public async Task A_chat_draft_cut_off_at_max_tokens_fails_and_posts_nothing_in_automatic_mode()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f, f);
        await r.SetModeOk("automatic");
        r.FakeOf().Respond((_, _) => Task.FromException<string>(new LeadModelException("max_tokens")));

        var draft = await OwnerPostsAndWaits(r, r.Owner1, "We move stock by van.");

        Assert.Equal("failed", draft.State);
        Assert.Equal("max_tokens", draft.FailureReason);
        await r.AssertOwnersSeeAssistantMessages(0);
    }

    // ---- The setting ----

    private static IHostEnvironment Env() => new HostingEnvironment { EnvironmentName = "Development", ContentRootPath = Path.GetTempPath() };

    private static IConfiguration Config(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(v => v.Key, v => v.Value)).Build();

    [Fact]
    public void The_person_limit_defaults_to_ten_and_a_set_value_is_read()
    {
        var problems = new StartupProblems();
        Assert.Equal(10, AiSettings.Read(Config(), Env(), problems)!.MaxLeadCallsPerPersonPerHour);
        Assert.Equal(7, AiSettings.Read(Config(("Ai:MaxLeadCallsPerPersonPerHour", "7")), Env(), problems)!.MaxLeadCallsPerPersonPerHour);
        Assert.Empty(problems.All);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-2")]
    [InlineData("often")]
    public void A_person_limit_that_is_not_a_whole_number_above_zero_is_a_startup_problem(string value)
    {
        var problems = new StartupProblems();

        Assert.Null(AiSettings.Read(Config(("Ai:MaxLeadCallsPerPersonPerHour", value)), Env(), problems));

        var problem = Assert.Single(problems.All);
        Assert.Contains("Ai:MaxLeadCallsPerPersonPerHour", problem);
        Assert.DoesNotContain(value, problem);
    }
}

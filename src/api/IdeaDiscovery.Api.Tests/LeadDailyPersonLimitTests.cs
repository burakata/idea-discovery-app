using System.Net;
using Microsoft.AspNetCore.Hosting;
using static IdeaDiscovery.Api.Tests.AiModesTestSupport;
using static IdeaDiscovery.Api.Tests.ConversationsTestSupport;
using static IdeaDiscovery.Api.Tests.LeadHelpers;
using static IdeaDiscovery.Api.Tests.LeadTestSupport;
using static IdeaDiscovery.Api.Tests.ProjectsTestSupport;

namespace IdeaDiscovery.Api.Tests;

// The daily limit on drafts a person triggers (Ai:MaxLeadCallsPerPersonPerDay), counted across
// projects so one owner cannot use up the app-wide daily pool. The hourly one stays at its default.
public class LeadDailyPersonLimitTests
{
    private static async Task<Draft> PostsAndWaits(Room r, Guid projectId, Person who, string text, params Guid[] ignoring)
    {
        r.F.Tick();
        await who.PostMessage(projectId, text);
        return await r.Burak.WaitForDraft(projectId, ignoring);
    }

    private static async Task Reject(Room r, Guid projectId, Draft draft) =>
        Assert.Equal(HttpStatusCode.NoContent, (await r.Burak.Post(RejectUrl(projectId, draft.Id))).StatusCode);

    private static async Task<Room> RoomWithDailyLimit(RoomsFactory f, int limit) =>
        await NewRoom(f.WithWebHostBuilder(b => b.UseSetting("Ai:MaxLeadCallsPerPersonPerDay", limit.ToString())), f);

    [Fact]
    public async Task An_owner_over_the_daily_limit_gets_cap_reached_and_no_model_call_even_under_the_hourly_limit()
    {
        using var f = new RoomsFactory();
        var r = await RoomWithDailyLimit(f, 2);
        var seen = new List<Guid>();
        for (var i = 0; i < 2; i++)
        {
            var draft = await PostsAndWaits(r, r.ProjectId, r.Owner1, $"Message {i}.", seen.ToArray());
            Assert.Equal("ready", draft.State);
            await Reject(r, r.ProjectId, draft);
            seen.Add(draft.Id);
        }

        // Hours later: the hourly count is empty, the daily one is full.
        f.Clock.Advance(TimeSpan.FromHours(3));
        var capped = await PostsAndWaits(r, r.ProjectId, r.Owner1, "One too many today.", seen.ToArray());

        Assert.Equal("failed", capped.State);
        Assert.Equal("cap_reached", capped.FailureReason);
        Assert.Equal(2, r.FakeOf().Calls.Count);
        await r.AssertOwnersSeeAssistantMessages(0);
        seen.Add(capped.Id);

        // The other owner is still served.
        var other = await PostsAndWaits(r, r.ProjectId, r.Owner2, "I am the other owner.", seen.ToArray());
        Assert.Equal("ready", other.State);
    }

    [Fact]
    public async Task The_daily_limit_counts_an_owners_drafts_across_projects()
    {
        using var f = new RoomsFactory();
        var r = await RoomWithDailyLimit(f, 2);
        var second = await r.Burak.CreateProject("Another idea");
        r.Host.AddMember(f, second, r.Owner1Id);

        var first = await PostsAndWaits(r, r.ProjectId, r.Owner1, "In the first project.");
        Assert.Equal("ready", first.State);
        await Reject(r, r.ProjectId, first);
        var inSecond = await PostsAndWaits(r, second, r.Owner1, "In the second project.");
        Assert.Equal("ready", inSecond.State);
        await Reject(r, second, inSecond);

        var capped = await PostsAndWaits(r, r.ProjectId, r.Owner1, "Back in the first.", first.Id);
        Assert.Equal("cap_reached", capped.FailureReason);
        var cappedToo = await PostsAndWaits(r, second, r.Owner1, "And in the second.", inSecond.Id);
        Assert.Equal("cap_reached", cappedToo.FailureReason);
        Assert.Equal(2, r.FakeOf().Calls.Count);
    }

    [Fact]
    public async Task Burak_is_not_limited_by_the_daily_limit()
    {
        using var f = new RoomsFactory();
        var r = await RoomWithDailyLimit(f, 1);
        var seen = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            var draft = await PostsAndWaits(r, r.ProjectId, r.Burak, $"@Lead what do you make of this? ({i})", seen.ToArray());
            Assert.Equal("ready", draft.State);
            Assert.Null(draft.FailureReason);
            await Reject(r, r.ProjectId, draft);
            seen.Add(draft.Id);
        }
        Assert.Equal(3, r.FakeOf().Calls.Count);
    }

    [Fact]
    public async Task Drafts_older_than_a_day_and_drafts_refused_for_the_limit_do_not_count()
    {
        using var f = new RoomsFactory();
        var r = await RoomWithDailyLimit(f, 1);

        var first = await PostsAndWaits(r, r.ProjectId, r.Owner1, "Day one.");
        Assert.Equal("ready", first.State);
        await Reject(r, r.ProjectId, first);

        f.Clock.Advance(TimeSpan.FromHours(12));
        var refused = await PostsAndWaits(r, r.ProjectId, r.Owner1, "Too soon.", first.Id);
        Assert.Equal("cap_reached", refused.FailureReason);

        // The first draft is now outside the day; the refused one is inside it and counts for nothing.
        f.Clock.Advance(TimeSpan.FromHours(13));
        var allowed = await PostsAndWaits(r, r.ProjectId, r.Owner1, "A new day.", first.Id, refused.Id);
        Assert.Equal("ready", allowed.State);
        Assert.Equal(2, r.FakeOf().Calls.Count);
    }
}

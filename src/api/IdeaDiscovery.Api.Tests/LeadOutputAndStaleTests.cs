using static IdeaDiscovery.Api.Tests.AiModesTestSupport;
using static IdeaDiscovery.Api.Tests.ConversationsTestSupport;
using static IdeaDiscovery.Api.Tests.LeadHelpers;
using static IdeaDiscovery.Api.Tests.LeadTestSupport;
using IdeaDiscovery.Api.Lead;

namespace IdeaDiscovery.Api.Tests;

public class LeadOutputAndStaleTests
{
    [Theory]
    [InlineData("NO_PUBLIC_REPLY")]
    [InlineData("")]
    [InlineData(null)]
    public async Task Automatic_processes_a_new_mention_even_when_the_previous_call_could_not_reply(string? answer)
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f, f);
        await r.SetModeOk("automatic");
        var gate = new Gate();
        r.FakeOf().Respond(async (_, ct) =>
        {
            await gate.Answer.WaitAsync(ct);
            return answer ?? throw new InvalidOperationException();
        });
        await r.OwnerSays("We move stock by van.");
        await r.WaitForModelCalls(1);

        f.Tick();
        var second = await r.Owner2.PostMessage(r.ProjectId, "@Lead What about other vehicles?");
        f.QueueAnswer("Which other vehicles do you use?");
        gate.Release("Continue");
        var fresh = await r.Burak.WaitForState(r.ProjectId, "published");

        Assert.Equal(second.Id, fresh.AnswersMessageId);
        Assert.Equal("mention", fresh.Trigger);
        Assert.Equal(2, r.FakeOf().Calls.Count);
        Assert.Contains("What about other vehicles?", r.FakeOf().Calls.Last().Context);
        Assert.Equal("Which other vehicles do you use?", Assert.Single(await r.Owner1.AssistantMessages(r)).Text);
    }

    [Theory]
    [InlineData("NO_PUBLIC_REPLY")]
    [InlineData("No_Public_Reply")]
    [InlineData("no_public_reply")]
    [InlineData(@"NO\_PUBLIC\_REPLY")]
    [InlineData("Sure. nO_pUbLiC_rEpLy, thanks")]
    public void These_are_no_reply(string text) => Assert.True(LeadOutput.IsNoReply(text));

    [Theory]
    [InlineData("")]
    [InlineData("Thank you. Who moves the stock today?")]
    [InlineData("NO PUBLIC REPLY")]
    [InlineData("public reply")]
    public void These_are_not(string text) => Assert.False(LeadOutput.IsNoReply(text));

    // Owner A's draft is being written when owner B writes: B's message found a draft open,
    // so A's stale draft must be replaced, not left waiting for Burak.
    [Fact]
    public async Task Automatic_a_stale_draft_is_replaced_when_another_owner_wrote_meanwhile()
    {
        using var f = new RoomsFactory();
        var r = await NewRoom(f, f);
        await r.SetModeOk("automatic");
        var gate = r.HoldNextAnswer();
        await r.OwnerSays("We move stock by van.");
        await r.WaitForModelCalls(1);

        f.Tick();
        var second = await r.Owner2.PostMessage(r.ProjectId, "And by train sometimes.");
        f.QueueAnswer("Fresh answer to both of you.");
        gate.Release("Old answer that must not be posted.");
        var fresh = await r.Burak.WaitForState(r.ProjectId, "published");

        Assert.Equal("Fresh answer to both of you.", fresh.Text);
        Assert.Equal(second.Id, fresh.AnswersMessageId);
        var all = await r.Burak.Drafts(r.ProjectId);
        Assert.Equal(2, all.Count);
        Assert.Contains(all, d => d.State == "closed");
        await r.AssertOwnersSeeAssistantMessages(1);
        var posted = Assert.Single(await r.Owner1.AssistantMessages(r));
        Assert.Equal("Fresh answer to both of you.", posted.Text);
    }
}

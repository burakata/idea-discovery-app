using IdeaDiscovery.Api.Lead;

namespace IdeaDiscovery.Api.Tests;

public class LeadMentionTests
{
    [Theory]
    [InlineData("@Lead")]
    [InlineData("@lead what now?")]
    [InlineData("@LEAD")]
    [InlineData("Ayse, @Lead, can you help?")]
    [InlineData("Do you agree @Lead.")]
    [InlineData("(@Lead)")]
    [InlineData("first line\n@Lead")]
    public void These_call_the_Lead(string text) => Assert.True(LeadMention.Calls(text));

    [Theory]
    [InlineData("")]
    [InlineData("Lead")]
    [InlineData("@Leader")]
    [InlineData("@Leadership matters")]
    [InlineData("@Lead_2")]
    [InlineData("@Lead1")]
    [InlineData("x@Lead")]
    [InlineData("ayse@lead.example")]
    [InlineData("@Clarity Reviewer")]
    [InlineData("@Specialist")]
    public void These_do_not(string text) => Assert.False(LeadMention.Calls(text));
}

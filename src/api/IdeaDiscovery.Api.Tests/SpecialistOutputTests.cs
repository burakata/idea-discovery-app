using System.Text.Json;
using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Specialists;

namespace IdeaDiscovery.Api.Tests;

// The one place that reads a specialist's answer: only the agreed shape passes, and what the
// model cites or invents is checked, not trusted.
public class SpecialistOutputTests
{
    private static readonly IReadOnlySet<int> Sent = new HashSet<int> { 1, 2, 3 };

    private static string Review(
        string finding = "A finding.", object[]? evidence = null, object? ambiguity = null, string? issue = null,
        object? nextAction = null, string why = "It matters.", string? caution = null) =>
        JsonSerializer.Serialize(new
        {
            finding,
            evidence = evidence ?? [new { message = 2, point = "A point." }],
            ambiguity,
            interviewerIssue = issue,
            nextAction = nextAction ?? new { kind = "none", text = (string?)null, language = (string?)null, when = "later" },
            why,
            caution,
        });

    private static SpecialistOutput.Result Parse(string? output) =>
        SpecialistOutput.Parse(AgentRole.ClarityReviewer, output, Sent);

    [Fact]
    public void A_valid_review_is_kept_and_its_cited_numbers_returned()
    {
        var result = Parse(Review(evidence: [new { message = 3, point = "p" }, new { message = 1, point = "q" }]));

        Assert.True(result.Valid);
        Assert.Equal([3, 1], result.Cited);
        var json = JsonDocument.Parse(result.Json!).RootElement;
        Assert.Equal("A finding.", json.GetProperty("finding").GetString());
        Assert.Equal("none", json.GetProperty("nextAction").GetProperty("kind").GetString());
    }

    [Fact]
    public void A_fence_around_the_json_is_removed()
    {
        Assert.True(Parse("```json\n" + Review() + "\n```").Valid);
        Assert.True(Parse("```\n" + Review() + "\n```").Valid);
    }

    [Fact]
    public void Evidence_citing_a_number_that_was_not_sent_is_dropped_and_the_rest_stays()
    {
        var result = Parse(Review(evidence: [new { message = 99, point = "p" }, new { message = 2, point = "q" }]));

        Assert.True(result.Valid);
        Assert.Equal([2], result.Cited);
        Assert.Equal(1, JsonDocument.Parse(result.Json!).RootElement.GetProperty("evidence").GetArrayLength());
    }

    [Fact]
    public void A_message_is_cited_once_and_at_most_three_lines_are_kept()
    {
        var result = Parse(Review(evidence: [new { message = 1, point = "a" }, new { message = 1, point = "b" }]));
        Assert.Equal([1], result.Cited);

        var many = SpecialistOutput.Parse(AgentRole.ClarityReviewer, Review(evidence:
            [new { message = 1, point = "a" }, new { message = 2, point = "b" }, new { message = 3, point = "c" }, new { message = 4, point = "d" }]),
            new HashSet<int> { 1, 2, 3, 4 });
        Assert.Equal([1, 2, 3], many.Cited);
    }

    [Fact]
    public void A_field_the_model_made_up_is_not_stored()
    {
        var json = Review().TrimEnd('}') + ",\"secret\":\"leak\"}";

        var result = Parse(json);

        Assert.True(result.Valid);
        Assert.DoesNotContain("leak", result.Json);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("\"text\"")]
    [InlineData("{}")]
    [InlineData("{\"finding\":\"x\",\"why\":\"y\",\"evidence\":\"none\"}")]
    public void Anything_but_the_agreed_object_is_invalid(string? output)
    {
        var result = Parse(output);

        Assert.False(result.Valid);
        Assert.Null(result.Json);
        Assert.Empty(result.Cited);
    }

    [Fact]
    public void Kinds_languages_and_times_outside_their_lists_are_invalid()
    {
        Assert.False(Parse(Review(ambiguity: new { kind = "quarrel", text = "t" })).Valid);
        Assert.True(Parse(Review(ambiguity: new { kind = "own_correction", text = "t" })).Valid);
        Assert.False(Parse(Review(nextAction: new { kind = "shout", text = (string?)null, language = (string?)null, when = "now" })).Valid);
        Assert.False(Parse(Review(nextAction: new { kind = "question", text = "Q?", language = "fr", when = "now" })).Valid);
        Assert.False(Parse(Review(nextAction: new { kind = "question", text = "Q?", language = "en", when = "soon" })).Valid);
    }

    [Fact]
    public void A_question_or_recap_needs_its_words_and_language()
    {
        Assert.False(Parse(Review(nextAction: new { kind = "question", text = (string?)null, language = "en", when = "now" })).Valid);
        Assert.False(Parse(Review(nextAction: new { kind = "recap", text = "Words.", language = (string?)null, when = "now" })).Valid);
        Assert.True(Parse(Review(nextAction: new { kind = "question", text = "Q?", language = "tr", when = "now" })).Valid);
    }

    [Fact]
    public void Texts_over_their_caps_are_invalid()
    {
        var long601 = new string('x', 601);
        Assert.True(Parse(Review(finding: new string('x', 600))).Valid);
        Assert.False(Parse(Review(finding: long601)).Valid);
        Assert.False(Parse(Review(why: long601)).Valid);
        Assert.False(Parse(Review(caution: long601)).Valid);
        Assert.False(Parse(Review(evidence: [new { message = 1, point = long601 }])).Valid);
        Assert.False(Parse(Review(finding: "   ")).Valid);
    }

    [Fact]
    public void The_domain_specialists_answer_is_checked_the_same_way()
    {
        string Answer(string explanation = "Plain words.", string question = "Is it close?", string language = "en") =>
            JsonSerializer.Serialize(new { explanation, question, language });
        SpecialistOutput.Result Domain(string? output) => SpecialistOutput.Parse(AgentRole.DomainSpecialist, output, Sent);

        Assert.True(Domain(Answer()).Valid);
        Assert.True(Domain("```json\n" + Answer(language: "tr") + "\n```").Valid);
        Assert.True(Domain(Answer(explanation: new string('x', 1500))).Valid);
        Assert.False(Domain(Answer(explanation: new string('x', 1501))).Valid);
        Assert.False(Domain(Answer(question: "")).Valid);
        Assert.False(Domain(Answer(language: "de")).Valid);
        Assert.False(Domain("{\"explanation\":\"x\"}").Valid);
        Assert.False(Domain("nope").Valid);
        Assert.Empty(Domain(Answer()).Cited);
    }
}

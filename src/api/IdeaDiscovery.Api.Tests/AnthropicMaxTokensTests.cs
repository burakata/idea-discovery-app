using System.Net;
using System.Text;
using System.Text.Json;
using IdeaDiscovery.Api.Lead;
using IdeaDiscovery.Api.Translations;

namespace IdeaDiscovery.Api.Tests;

// What each model seam sends as max_tokens, and a reply cut off at the limit.
public class AnthropicMaxTokensTests
{
    private sealed class Handler(string body) : HttpMessageHandler
    {
        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Bodies.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private static string Message(string stopReason) =>
        "{\"id\":\"msg_test\",\"type\":\"message\",\"role\":\"assistant\",\"model\":\"claude-test-model\","
        + "\"content\":[{\"type\":\"text\",\"text\":\"A half-finished sent\"}],"
        + $"\"stop_reason\":\"{stopReason}\",\"stop_sequence\":null,\"usage\":{{\"input_tokens\":3,\"output_tokens\":2}}}}";

    private static AiSettings Settings() => new(AiProvider.Anthropic, "claude-test-model", "sk-ant-test-key-not-real", 60, 20, 200);

    private static int SentMaxTokens(Handler handler) =>
        JsonDocument.Parse(Assert.Single(handler.Bodies)).RootElement.GetProperty("max_tokens").GetInt32();

    [Fact]
    public async Task A_chat_draft_sends_4000_and_a_summary_run_16000()
    {
        var chat = new Handler(Message("end_turn"));
        var summary = new Handler(Message("end_turn"));

        await new AnthropicLeadModel(Settings(), new HttpClient(chat), 0)
            .DraftAsync(new LeadModelRequest("System.", "Context.", "en", LeadRequestKind.ChatDraft), CancellationToken.None);
        await new AnthropicLeadModel(Settings(), new HttpClient(summary), 0)
            .DraftAsync(new LeadModelRequest("System.", "Context.", "en", LeadRequestKind.SummaryProposals), CancellationToken.None);

        Assert.Equal(4000, SentMaxTokens(chat));
        Assert.Equal(16000, SentMaxTokens(summary));
    }

    [Fact]
    public async Task A_translation_sends_16000()
    {
        var handler = new Handler(Message("end_turn"));

        await new AnthropicTranslationModel(Settings(), new HttpClient(handler), 0)
            .TranslateAsync(new TranslationRequest("System.", "Content.", "tr", "Text."), CancellationToken.None);

        Assert.Equal(16000, SentMaxTokens(handler));
    }

    [Fact]
    public async Task A_max_tokens_stop_throws_the_reason_max_tokens_for_every_seam_and_returns_no_text()
    {
        var lead = new Handler(Message("max_tokens"));
        var summary = new Handler(Message("max_tokens"));
        var translation = new Handler(Message("max_tokens"));

        var chatError = await Assert.ThrowsAsync<LeadModelException>(() => new AnthropicLeadModel(Settings(), new HttpClient(lead), 0)
            .DraftAsync(new LeadModelRequest("System.", "Context.", "en"), CancellationToken.None));
        var summaryError = await Assert.ThrowsAsync<LeadModelException>(() => new AnthropicLeadModel(Settings(), new HttpClient(summary), 0)
            .DraftAsync(new LeadModelRequest("System.", "Context.", "en", LeadRequestKind.SummaryProposals), CancellationToken.None));
        var translationError = await Assert.ThrowsAsync<LeadModelException>(() => new AnthropicTranslationModel(Settings(), new HttpClient(translation), 0)
            .TranslateAsync(new TranslationRequest("System.", "Content.", "tr", "Text."), CancellationToken.None));

        Assert.Equal("max_tokens", chatError.Reason);
        Assert.Equal("max_tokens", summaryError.Reason);
        Assert.Equal("max_tokens", translationError.Reason);
    }
}

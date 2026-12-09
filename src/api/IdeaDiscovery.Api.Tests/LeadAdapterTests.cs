using System.Net;
using System.Text;
using System.Text.Json;
using IdeaDiscovery.Api.Lead;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;

namespace IdeaDiscovery.Api.Tests;

// The Anthropic adapter answered by a fake HTTP handler (no network), and the AI settings.
public class LeadAdapterTests
{
    private const string Key = "sk-ant-test-key-not-real";

    private sealed class Handler(Func<HttpStatusCode> status, string body) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls.Add((request, await request.Content!.ReadAsStringAsync(cancellationToken)));
            return new HttpResponseMessage(status()) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private static string Message(string stopReason, string text = "") =>
        "{\"id\":\"msg_test\",\"type\":\"message\",\"role\":\"assistant\",\"model\":\"claude-test-model\","
        + (text.Length == 0 ? "\"content\":[]," : $"\"content\":[{{\"type\":\"text\",\"text\":\"{text}\"}}],")
        + $"\"stop_reason\":\"{stopReason}\",\"stop_sequence\":null,\"usage\":{{\"input_tokens\":3,\"output_tokens\":2}}}}";

    private static AiSettings Settings() =>
        new(AiProvider.Anthropic, "claude-test-model", Key, 60, 20, 200);

    private static AnthropicLeadModel Model(Handler handler) =>
        new(Settings(), new HttpClient(handler), maxRetries: 0);

    private static readonly LeadModelRequest Request = new("The system prompt.", "The context.", "en");

    [Fact]
    public async Task A_refusal_stop_reason_becomes_the_failure_reason_refusal()
    {
        var handler = new Handler(() => HttpStatusCode.OK, Message("refusal"));

        var error = await Assert.ThrowsAsync<LeadModelException>(() => Model(handler).DraftAsync(Request, CancellationToken.None));

        Assert.Equal("refusal", error.Reason);
    }

    [Fact]
    public async Task A_normal_answer_is_its_text_and_the_request_carries_the_prompt_the_context_the_model_and_the_effort()
    {
        var handler = new Handler(() => HttpStatusCode.OK, Message("end_turn", "Thank you. Who moves the stock?"));

        var text = await Model(handler).DraftAsync(Request, CancellationToken.None);

        Assert.Equal("Thank you. Who moves the stock?", text);
        var (request, body) = Assert.Single(handler.Calls);
        // The SDK sends the API key as a bearer token (its documentation says so).
        Assert.Equal("Bearer " + Key, request.Headers.Authorization!.ToString());
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;
        Assert.Equal("claude-test-model", root.GetProperty("model").GetString());
        Assert.Equal(AnthropicLeadModel.ChatDraftMaxTokens, root.GetProperty("max_tokens").GetInt32());
        Assert.Contains("The system prompt.", root.GetProperty("system").GetRawText());
        var user = Assert.Single(root.GetProperty("messages").EnumerateArray());
        Assert.Equal("user", user.GetProperty("role").GetString());
        Assert.Contains("The context.", user.GetProperty("content").GetRawText());
        Assert.Equal("medium", root.GetProperty("output_config").GetProperty("effort").GetString());
        // Opus 5.5 always thinks: a thinking setting would be refused.
        Assert.False(root.TryGetProperty("thinking", out _));
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, "rate_limited")]
    [InlineData(HttpStatusCode.InternalServerError, "provider_unavailable")]
    [InlineData(HttpStatusCode.Unauthorized, "error")]
    [InlineData(HttpStatusCode.BadRequest, "error")]
    public async Task A_provider_error_becomes_a_short_reason_and_never_carries_provider_text(HttpStatusCode status, string reason)
    {
        var handler = new Handler(() => status,
            "{\"type\":\"error\",\"error\":{\"type\":\"api_error\",\"message\":\"PROVIDER-TEXT-ECHOING-THE-PROMPT\"}}");

        var error = await Assert.ThrowsAsync<LeadModelException>(() => Model(handler).DraftAsync(Request, CancellationToken.None));

        Assert.Equal(reason, error.Reason);
        Assert.Equal(reason, error.Message);
        Assert.DoesNotContain("PROVIDER-TEXT", error.ToString());
        Assert.DoesNotContain(Key, error.ToString());
    }

    // ---- Settings ----

    private static IHostEnvironment Env(string name) => new HostingEnvironment { EnvironmentName = name, ContentRootPath = Path.GetTempPath() };

    private static IConfiguration Config(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(v => v.Key, v => v.Value)).Build();

    [Fact]
    public void Anthropic_needs_a_model_and_a_key_and_the_key_is_not_printed()
    {
        var missing = new StartupProblems();
        Assert.Null(AiSettings.Read(Config(("Ai:Provider", "Anthropic")), Env("Production"), missing));
        Assert.Contains(missing.All, p => p.Contains("Ai:Model"));
        Assert.Contains(missing.All, p => p.Contains("Ai:Anthropic:ApiKey"));

        var good = new StartupProblems();
        var settings = AiSettings.Read(
            Config(("Ai:Provider", "anthropic"), ("Ai:Model", "claude-opus-5-5"), ("Ai:Anthropic:ApiKey", Key)),
            Env("Production"), good);
        Assert.Empty(good.All);
        Assert.Equal(AiProvider.Anthropic, settings!.Provider);
        Assert.Equal(Key, settings.AnthropicApiKey);
        Assert.Equal(AiSettings.DefaultTimeoutSeconds, settings.TimeoutSeconds);
        Assert.Equal(AiSettings.DefaultMaxDraftsPerProjectPerHour, settings.MaxDraftsPerProjectPerHour);
        Assert.Equal(AiSettings.DefaultMaxDraftsPerDay, settings.MaxDraftsPerDay);
        Assert.DoesNotContain(Key, settings.ToString());
    }

    [Fact]
    public void Outside_Development_a_provider_is_required_and_Fake_is_refused_and_in_Development_both_are_fine()
    {
        var unset = new StartupProblems();
        var fake = new StartupProblems();
        var developmentUnset = new StartupProblems();
        var developmentFake = new StartupProblems();

        Assert.Null(AiSettings.Read(Config(), Env("Production"), unset));
        Assert.Null(AiSettings.Read(Config(("Ai:Provider", "Fake")), Env("Production"), fake));
        Assert.Equal(AiProvider.None, AiSettings.Read(Config(), Env("Development"), developmentUnset)!.Provider);
        Assert.Equal(AiProvider.Fake, AiSettings.Read(Config(("Ai:Provider", "Fake")), Env("Development"), developmentFake)!.Provider);

        Assert.Contains(unset.All, p => p.Contains("Ai:Provider"));
        Assert.Contains(fake.All, p => p.Contains("Ai:Provider") && p.Contains("Development"));
        Assert.Empty(developmentUnset.All);
        Assert.Empty(developmentFake.All);
    }

    [Theory]
    [InlineData("Ai:TimeoutSeconds", "0")]
    [InlineData("Ai:MaxDraftsPerProjectPerHour", "-3")]
    [InlineData("Ai:MaxDraftsPerDay", "many")]
    public void A_number_setting_that_is_not_a_whole_number_above_zero_is_refused_without_repeating_it(string key, string value)
    {
        var problems = new StartupProblems();

        Assert.Null(AiSettings.Read(Config(("Ai:Provider", "Fake"), (key, value)), Env("Development"), problems));

        var problem = Assert.Single(problems.All);
        Assert.Contains(key, problem);
        Assert.DoesNotContain(value, problem);
    }

    [Fact]
    public void An_unknown_provider_is_refused_without_repeating_its_value()
    {
        var secret = "sk-ant-looks-like-a-key-in-the-wrong-place";
        var problems = new StartupProblems();

        Assert.Null(AiSettings.Read(Config(("Ai:Provider", secret)), Env("Production"), problems));

        var problem = Assert.Single(problems.All);
        Assert.Contains("Ai:Provider", problem);
        Assert.DoesNotContain(secret, problem);
    }
}

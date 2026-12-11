using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;

namespace IdeaDiscovery.Api.Lead;

// A failure the workers store as the failure reason. The message is the reason
// itself: no provider text, and nothing that could hold what people wrote.
public sealed class LeadModelException(string reason, int? status = null) : Exception(reason)
{
    public string Reason { get; } = reason;

    // The provider's HTTP status, when it answered with one (for the operational log only).
    public int? Status { get; } = status;
}

// The one place that calls Anthropic's Messages API, through the official C# SDK, for
// every model seam (the Lead's drafts and the translations). The key and model come
// from settings. The SDK retries 429 and 5xx twice by itself; there is no other retry
// loop (each retry costs money).
public sealed class AnthropicMessages
{
    // The default for calls that write long output (summary suggestions, translations).
    public const int MaxTokens = 16000;

    private readonly AnthropicClient _client;
    private readonly string _model;

    // `http` and `maxRetries` are for tests, which answer without the network.
    public AnthropicMessages(AiSettings settings, HttpClient? http = null, int maxRetries = 2)
    {
        _model = settings.Model ?? throw new InvalidOperationException("Ai:Model is not set.");
        var apiKey = settings.AnthropicApiKey ?? throw new InvalidOperationException("Ai:Anthropic:ApiKey is not set.");
        var timeout = TimeSpan.FromSeconds(settings.TimeoutSeconds);
        _client = http is null
            ? new AnthropicClient { ApiKey = apiKey, Timeout = timeout, MaxRetries = maxRetries }
            : new AnthropicClient { ApiKey = apiKey, Timeout = timeout, MaxRetries = maxRetries, HttpClient = http };
    }

    // The model's text. Throws LeadModelException with a short reason on any failure.
    public async Task<string> CompleteAsync(string systemPrompt, string content, int maxTokens, CancellationToken cancellationToken)
    {
        Message response;
        try
        {
            response = await _client.Messages.Create(new MessageCreateParams
            {
                Model = _model,
                MaxTokens = maxTokens,
                System = systemPrompt,
                // Opus 5.5 always thinks: no Thinking setting is sent, only how hard it thinks.
                OutputConfig = new OutputConfig { Effort = Effort.Medium },
                Messages = [new UserMessageParam { Content = content }],
            }, cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // The SDK's own timeout, not the worker's.
            throw new LeadModelException("timeout");
        }
        catch (AnthropicRateLimitException ex) { throw new LeadModelException("rate_limited", (int)ex.StatusCode); }
        catch (Anthropic5xxException ex) { throw new LeadModelException("provider_unavailable", (int)ex.StatusCode); }
        catch (AnthropicIOException) { throw new LeadModelException("connection"); }
        catch (AnthropicApiException ex) { throw new LeadModelException("error", (int)ex.StatusCode); }

        if (response.StopReason == "refusal") throw new LeadModelException("refusal");
        // Cut off at the limit: never hand a half-finished text to any caller.
        if (response.StopReason == "max_tokens") throw new LeadModelException("max_tokens");
        return string.Concat(response.Content.Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text));
    }
}

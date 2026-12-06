using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;

namespace IdeaDiscovery.Api.Lead;

// A failure the worker stores as the draft's failure reason. The message is the
// reason itself: no provider text, and nothing that could hold what people wrote.
public sealed class LeadModelException(string reason) : Exception(reason)
{
    public string Reason { get; } = reason;
}

// The Lead's model on Anthropic's Messages API, through the official C# SDK. The
// key and model come from settings. The SDK retries 429 and 5xx twice by itself;
// there is no other retry loop (each retry costs money).
public sealed class AnthropicLeadModel : ILeadModel
{
    public const int MaxTokens = 16000;

    private readonly AnthropicClient _client;
    private readonly string _model;

    // `http` and `maxRetries` are for tests, which answer without the network.
    public AnthropicLeadModel(AiSettings settings, HttpClient? http = null, int maxRetries = 2)
    {
        _model = settings.Model ?? throw new InvalidOperationException("Ai:Model is not set.");
        var apiKey = settings.AnthropicApiKey ?? throw new InvalidOperationException("Ai:Anthropic:ApiKey is not set.");
        var timeout = TimeSpan.FromSeconds(settings.TimeoutSeconds);
        _client = http is null
            ? new AnthropicClient { ApiKey = apiKey, Timeout = timeout, MaxRetries = maxRetries }
            : new AnthropicClient { ApiKey = apiKey, Timeout = timeout, MaxRetries = maxRetries, HttpClient = http };
    }

    public async Task<string> DraftAsync(LeadModelRequest request, CancellationToken cancellationToken)
    {
        Message response;
        try
        {
            response = await _client.Messages.Create(new MessageCreateParams
            {
                Model = _model,
                MaxTokens = MaxTokens,
                System = request.SystemPrompt,
                // Opus 5.5 always thinks: no Thinking setting is sent, only how hard it thinks.
                OutputConfig = new OutputConfig { Effort = Effort.Medium },
                Messages = [new UserMessageParam { Content = request.Context }],
            }, cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // The SDK's own timeout, not the worker's.
            throw new LeadModelException("timeout");
        }
        catch (AnthropicRateLimitException) { throw new LeadModelException("rate_limited"); }
        catch (Anthropic5xxException) { throw new LeadModelException("provider_unavailable"); }
        catch (AnthropicIOException) { throw new LeadModelException("connection"); }
        catch (AnthropicApiException) { throw new LeadModelException("error"); }

        if (response.StopReason == "refusal") throw new LeadModelException("refusal");
        return string.Concat(response.Content.Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text));
    }
}

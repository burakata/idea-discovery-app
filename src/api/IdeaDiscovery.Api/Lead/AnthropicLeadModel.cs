namespace IdeaDiscovery.Api.Lead;

// The Lead's model on Anthropic's Messages API (see AnthropicMessages).
public sealed class AnthropicLeadModel : ILeadModel
{
    public const int MaxTokens = AnthropicMessages.MaxTokens;

    private readonly AnthropicMessages _messages;

    // `http` and `maxRetries` are for tests, which answer without the network.
    public AnthropicLeadModel(AiSettings settings, HttpClient? http = null, int maxRetries = 2) =>
        _messages = new AnthropicMessages(settings, http, maxRetries);

    public Task<string> DraftAsync(LeadModelRequest request, CancellationToken cancellationToken) =>
        _messages.CompleteAsync(request.SystemPrompt, request.Context, cancellationToken);
}

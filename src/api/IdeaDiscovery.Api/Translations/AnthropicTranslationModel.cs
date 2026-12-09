using IdeaDiscovery.Api.Lead;

namespace IdeaDiscovery.Api.Translations;

// The translation model on Anthropic's Messages API (see AnthropicMessages): the same
// provider, model and timeout as the Lead.
public sealed class AnthropicTranslationModel(AiSettings settings, HttpClient? http = null, int maxRetries = 2)
    : ITranslationModel
{
    private readonly AnthropicMessages _messages = new(settings, http, maxRetries);

    public Task<string> TranslateAsync(TranslationRequest request, CancellationToken cancellationToken) =>
        _messages.CompleteAsync(request.SystemPrompt, request.Content, AnthropicMessages.MaxTokens, cancellationToken);
}

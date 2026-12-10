namespace IdeaDiscovery.Api.Lead;

// The Lead's model on Anthropic's Messages API (see AnthropicMessages).
public sealed class AnthropicLeadModel : ILeadModel
{
    // On Claude Opus 5.5 thinking is always on and counts toward max_tokens. A chat reply is two
    // or three sentences (well under 300 tokens even in Turkish), so 4000 leaves over 3,500 for
    // medium-effort thinking and cuts the worst-case output cost of one chat call to a quarter.
    public const int ChatDraftMaxTokens = 4000;
    public const int SummaryProposalsMaxTokens = AnthropicMessages.MaxTokens;

    private readonly AnthropicMessages _messages;

    // `http` and `maxRetries` are for tests, which answer without the network.
    public AnthropicLeadModel(AiSettings settings, HttpClient? http = null, int maxRetries = 2) =>
        _messages = new AnthropicMessages(settings, http, maxRetries);

    public Task<string> DraftAsync(LeadModelRequest request, CancellationToken cancellationToken) =>
        _messages.CompleteAsync(
            request.SystemPrompt, request.Context,
            // Summary runs and the specialists answer with a JSON object, so they get the full budget.
            request.Kind == LeadRequestKind.ChatDraft ? ChatDraftMaxTokens : SummaryProposalsMaxTokens,
            cancellationToken);
}

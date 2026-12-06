namespace IdeaDiscovery.Api.Translations;

// What the model is given for one translation: the prompt, then the one message and the
// target language as the content. Text and Target repeat what Content holds, for the fake.
public sealed record TranslationRequest(string SystemPrompt, string Content, string Target, string Text);

// The seam between the translation worker and whichever model answers. It is separate
// from the Lead's, so translation calls never reach the Lead's model.
public interface ITranslationModel
{
    // The model's text. Throwing (a LeadModelException carries a reason) means the attempt fails.
    Task<string> TranslateAsync(TranslationRequest request, CancellationToken cancellationToken);
}

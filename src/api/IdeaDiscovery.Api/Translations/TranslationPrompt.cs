using IdeaDiscovery.Api.Lead;

namespace IdeaDiscovery.Api.Translations;

// The translation system prompt, loaded once at startup from prompts/translate.md
// (copied into the build output and the API image).
public sealed class TranslationPrompt
{
    public string Text { get; }
    public string Version { get; }

    private TranslationPrompt(PromptFile file)
    {
        Text = file.Text;
        Version = file.Version;
    }

    public static TranslationPrompt LoadFromBuildOutput() => Load(PromptFile.InBuildOutput("translate.md"));

    // Throws InvalidOperationException, saying what is wrong, when the file is missing or empty.
    public static TranslationPrompt Load(string path) =>
        new(PromptFile.Load(path, "The translation prompt", "translate.md"));
}

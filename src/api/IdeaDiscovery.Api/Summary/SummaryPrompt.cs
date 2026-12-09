using IdeaDiscovery.Api.Lead;

namespace IdeaDiscovery.Api.Summary;

// The system prompt for the Lead's summary suggestions, loaded once at startup from
// prompts/summary.md (copied into the build output and the API image). Each run stores the Version.
public sealed class SummaryPrompt
{
    public string Text { get; }
    public string Version { get; }

    private SummaryPrompt(PromptFile file)
    {
        Text = file.Text;
        Version = file.Version;
    }

    public static SummaryPrompt LoadFromBuildOutput() => Load(PromptFile.InBuildOutput("summary.md"));

    // Throws InvalidOperationException, saying what is wrong, when the file is missing or empty.
    public static SummaryPrompt Load(string path) => new(PromptFile.Load(path, "The summary prompt", "summary.md"));
}

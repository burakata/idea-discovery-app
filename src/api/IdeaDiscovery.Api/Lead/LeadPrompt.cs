namespace IdeaDiscovery.Api.Lead;

// The Lead's system prompt, loaded once at startup from prompts/interviewer.md
// (copied into the build output and the API image). Each draft stores the Version.
public sealed class LeadPrompt
{
    public string Text { get; }
    public string Version { get; }

    private LeadPrompt(PromptFile file)
    {
        Text = file.Text;
        Version = file.Version;
    }

    public static LeadPrompt LoadFromBuildOutput() => Load(PromptFile.InBuildOutput("interviewer.md"));

    // Throws InvalidOperationException, saying what is wrong, when the file is missing or empty.
    public static LeadPrompt Load(string path) => new(PromptFile.Load(path, "The Lead's prompt", "interviewer.md"));
}

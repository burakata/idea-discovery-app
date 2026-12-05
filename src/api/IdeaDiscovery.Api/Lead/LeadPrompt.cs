using System.Security.Cryptography;
using System.Text;

namespace IdeaDiscovery.Api.Lead;

// The Lead's system prompt, loaded once at startup from prompts/interviewer.md
// (copied into the build output and the API image). The prompt is never written in
// code. Version is a short hash of the file's bytes, stored with each draft so a
// draft can be traced to the wording that produced it.
public sealed class LeadPrompt
{
    public string Text { get; }
    public string Version { get; }

    private LeadPrompt(string text, string version)
    {
        Text = text;
        Version = version;
    }

    public static LeadPrompt LoadFromBuildOutput() =>
        Load(Path.Combine(AppContext.BaseDirectory, "Prompts", "interviewer.md"));

    // Throws InvalidOperationException, saying what is wrong, when the file is missing or empty.
    public static LeadPrompt Load(string path)
    {
        if (!File.Exists(path))
            throw new InvalidOperationException($"The Lead's prompt is missing. Add {path} (it is built from prompts/interviewer.md).");
        var bytes = File.ReadAllBytes(path);
        var text = Encoding.UTF8.GetString(bytes).TrimStart('﻿');
        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidOperationException($"The Lead's prompt is empty: {path}.");
        return new LeadPrompt(text, Convert.ToHexStringLower(SHA256.HashData(bytes))[..12]);
    }
}

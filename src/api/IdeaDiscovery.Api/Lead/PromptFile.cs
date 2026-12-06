using System.Security.Cryptography;
using System.Text;

namespace IdeaDiscovery.Api.Lead;

// A prompt loaded from a file in the build output (copied from prompts/). The prompt is
// never written in code. Version is a short hash of the file's bytes, so a result can be
// traced to the wording that produced it. Used for every prompt the API sends.
public sealed class PromptFile
{
    public string Text { get; }
    public string Version { get; }

    private PromptFile(string text, string version)
    {
        Text = text;
        Version = version;
    }

    public static string InBuildOutput(string fileName) => Path.Combine(AppContext.BaseDirectory, "Prompts", fileName);

    // Throws InvalidOperationException, saying what is wrong, when the file is missing or empty.
    // `what` names the prompt for the message, for example "The Lead's prompt".
    public static PromptFile Load(string path, string what, string sourceFile)
    {
        if (!File.Exists(path))
            throw new InvalidOperationException($"{what} is missing. Add {path} (it is built from prompts/{sourceFile}).");
        var bytes = File.ReadAllBytes(path);
        var text = Encoding.UTF8.GetString(bytes).TrimStart('﻿');
        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidOperationException($"{what} is empty: {path}.");
        return new PromptFile(text, Convert.ToHexStringLower(SHA256.HashData(bytes))[..12]);
    }
}

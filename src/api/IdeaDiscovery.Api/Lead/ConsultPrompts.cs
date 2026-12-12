namespace IdeaDiscovery.Api.Lead;

// The text of the Lead's private consult, loaded once at startup from prompts/consult.md: the
// "## offer" section (added to a chat-draft request that may consult) and the "## result" section
// (added, with the specialist's answer, to the second request). Never written in code.
public sealed class ConsultPrompts
{
    private readonly string _offer;
    private readonly string _result;

    public string Version { get; }

    private ConsultPrompts(string offer, string result, string version)
    {
        _offer = offer;
        _result = result;
        Version = version;
    }

    public static ConsultPrompts LoadFromBuildOutput() => Load(PromptFile.InBuildOutput("consult.md"));

    // Throws InvalidOperationException, saying what is wrong, when the file is missing, empty or lacks a section.
    public static ConsultPrompts Load(string path)
    {
        var file = PromptFile.Load(path, "The Lead's consult prompt", "consult.md");
        var sections = new Dictionary<string, string>();
        string? key = null;
        var body = new List<string>();
        void Close()
        {
            if (key is not null) sections[key] = string.Join('\n', body).Trim();
        }
        foreach (var line in file.Text.Split('\n').Select(l => l.TrimEnd('\r')))
        {
            if (line.StartsWith("## "))
            {
                Close();
                key = line[3..].Trim();
                body = [];
            }
            else body.Add(line);
        }
        Close();
        var missing = new[] { "offer", "result" }.Where(k => !sections.TryGetValue(k, out var text) || text.Length == 0).ToList();
        if (missing.Count > 0)
            throw new InvalidOperationException($"The Lead's consult prompt has no text for: {string.Join(", ", missing)} ({path}).");
        return new ConsultPrompts(sections["offer"], sections["result"], file.Version);
    }

    public string Offer() => $"<consult_offer private=\"true\">\n{_offer}\n</consult_offer>";

    // The specialist's checked answer (JSON), escaped so it cannot close the block.
    public string Result(string role, string resultJson) =>
        $"<specialist_result private=\"true\" specialist=\"{role}\">\n{_result}\n\n{LeadContext.EscapeText(resultJson)}\n</specialist_result>";
}

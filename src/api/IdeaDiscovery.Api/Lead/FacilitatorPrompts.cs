namespace IdeaDiscovery.Api.Lead;

// Burak's facilitator commands (PRD R17), loaded once at startup from prompts/facilitator.md
// (copied into the build output and the API image): one "## key" section per command. The one
// place that names the commands: the keys the API accepts, and which assistant each goes to.
public sealed class FacilitatorPrompts
{
    public const string StayHighLevel = "stay-high-level";

    // The commands that ask the Lead for a chat draft, and the focuses of a Clarity Reviewer run.
    public static readonly IReadOnlyList<string> LeadCommands = ["clarify", "real-example", "pause-questions", "correct"];
    public static readonly IReadOnlyList<string> ReviewerFocuses = ["find-gaps", "check-agreement", "review-pacing"];

    private readonly Dictionary<string, string> _sections;

    public string Version { get; }

    private FacilitatorPrompts(Dictionary<string, string> sections, string version)
    {
        _sections = sections;
        Version = version;
    }

    public static FacilitatorPrompts LoadFromBuildOutput() => Load(PromptFile.InBuildOutput("facilitator.md"));

    // Throws InvalidOperationException, saying what is wrong, when the file is missing, empty or lacks a section.
    public static FacilitatorPrompts Load(string path)
    {
        var file = PromptFile.Load(path, "The facilitator commands' prompt", "facilitator.md");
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
        var missing = LeadCommands.Concat(ReviewerFocuses).Append(StayHighLevel)
            .Where(k => !sections.TryGetValue(k, out var text) || text.Length == 0).ToList();
        if (missing.Count > 0)
            throw new InvalidOperationException(
                $"The facilitator commands' prompt has no text for: {string.Join(", ", missing)} ({path}).");
        return new FacilitatorPrompts(sections, file.Version);
    }

    // The block added to one request: Burak's private instruction, never to be quoted.
    public string Block(string key) =>
        $"<facilitator_instruction command=\"{key}\" from=\"Burak\" private=\"true\">\n{_sections[key]}\n</facilitator_instruction>";
}

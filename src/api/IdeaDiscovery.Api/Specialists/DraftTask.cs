using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Outputs;

namespace IdeaDiscovery.Api.Specialists;

// What one run drafts for an output, and which role drafts it: the Summary Editor the idea snapshot
// or one conversation's guide, the Visual Mapper the job flow, the Domain Specialist the comparison
// (with Burak's optional focus). Kept as the run's purpose ("next-guide:3"); the only place that reads
// or writes it. A comparison's purpose starts with a line break, which a typed Domain Specialist topic
// (trimmed) never does, so the two are never mistaken for each other.
public sealed record DraftTask(OutputKind Kind, int? Conversation, string? Focus = null)
{
    public const int MaxFocusLength = 400;

    public AgentRole Role => Kind switch
    {
        OutputKind.JobFlow => AgentRole.VisualMapper,
        OutputKind.SimilarBusinesses => AgentRole.DomainSpecialist,
        _ => AgentRole.SummaryEditor,
    };

    // For the audit log: never Burak's words.
    public string Name => Conversation is { } number
        ? $"{OutputContent.Slug(Kind)}:{number}"
        : OutputContent.Slug(Kind);

    public string ToPurpose() => Kind != OutputKind.SimilarBusinesses ? Name
        : Focus is null ? $"\n{Name}" : $"\n{Name}\n{Focus}";

    // Null when the run of this role drafts no output.
    public static DraftTask? Of(AgentRole role, string? purpose) =>
        Parse(purpose) is { } task && task.Role == role ? task : null;

    private static DraftTask? Parse(string? purpose)
    {
        if (purpose?.StartsWith('\n') == true)
        {
            var lines = purpose[1..].Split('\n', 2);
            return OutputContent.KindOf(lines[0]) == OutputKind.SimilarBusinesses
                ? new(OutputKind.SimilarBusinesses, null, lines.Length == 2 ? lines[1] : null)
                : null;
        }
        var parts = (purpose ?? "").Split(':');
        return OutputContent.KindOf(parts[0]) switch
        {
            OutputKind.JobFlow when parts.Length == 1 => new(OutputKind.JobFlow, null),
            OutputKind.IdeaSnapshot when parts.Length == 1 => new(OutputKind.IdeaSnapshot, null),
            OutputKind.NextGuide when parts.Length == 2 && int.TryParse(parts[1], out var number) && number > 0 =>
                new(OutputKind.NextGuide, number),
            _ => null,
        };
    }
}

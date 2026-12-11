using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Outputs;

namespace IdeaDiscovery.Api.Specialists;

// What one Summary Editor run drafts: the idea snapshot, or the guide of one conversation. Kept as
// the run's purpose ("idea-snapshot", "next-guide:3"); the only place that reads or writes it.
public sealed record SummaryEditorTask(OutputKind Kind, int? Conversation)
{
    public string ToPurpose() => Conversation is { } number
        ? $"{OutputContent.Slug(Kind)}:{number}"
        : OutputContent.Slug(Kind);

    // Null for anything else: the other outputs are not the Summary Editor's.
    public static SummaryEditorTask? Parse(string? purpose)
    {
        var parts = (purpose ?? "").Split(':');
        return OutputContent.KindOf(parts[0]) switch
        {
            OutputKind.IdeaSnapshot when parts.Length == 1 => new(OutputKind.IdeaSnapshot, null),
            OutputKind.NextGuide when parts.Length == 2 && int.TryParse(parts[1], out var number) && number > 0 =>
                new(OutputKind.NextGuide, number),
            _ => null,
        };
    }
}

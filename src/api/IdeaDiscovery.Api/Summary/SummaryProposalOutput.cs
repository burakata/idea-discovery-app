using System.Text.Json;
using IdeaDiscovery.Api.Data;

namespace IdeaDiscovery.Api.Summary;

// The one place that reads the model's answer to a summary run. The answer is JSON,
// optionally inside a ```json fence: { "proposals": [ ... ] }. Anything that is not that fails
// the whole answer; inside it each proposal is checked on its own and a bad one is dropped
// while the rest stay (at most MaxProposals, in the model's order). Nothing the model writes
// is trusted: refs and message numbers must be ones the run actually sent.
public static class SummaryProposalOutput
{
    public const int MaxProposals = 5;

    // A statement the model may reword, by the ref it was shown.
    public sealed record StatementRef(Guid Id, SummaryGroup Group, int Version, DateTime UpdatedAt = default);

    public sealed record Proposal(
        SummaryProposalAction Action, SummaryGroup Group, Dictionary<string, string> Texts,
        StatementRef? Statement, List<int> Messages);

    // Valid is false when the answer is not the agreed shape; Proposals is then empty.
    public sealed record Result(bool Valid, List<Proposal> Proposals);

    // `statements`: ref ("S1") to statement, for every statement the run showed. `messages`: the
    // numbers of the people's messages the run sent to the model.
    public static Result Parse(
        string? output, IReadOnlyDictionary<string, StatementRef> statements, IReadOnlySet<int> messages)
    {
        var invalid = new Result(false, []);
        JsonElement list;
        try
        {
            using var document = JsonDocument.Parse(StripFence(output ?? ""));
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("proposals", out var found)
                || found.ValueKind != JsonValueKind.Array) return invalid;
            list = found.Clone();
        }
        catch (JsonException) { return invalid; }

        var kept = new List<Proposal>();
        var reworded = new HashSet<Guid>();
        foreach (var item in list.EnumerateArray())
        {
            if (kept.Count == MaxProposals) break;
            var proposal = Check(item, statements, messages);
            if (proposal is null) continue;
            // A second proposal for the same statement is dropped.
            if (proposal.Statement is { } target && !reworded.Add(target.Id)) continue;
            kept.Add(proposal);
        }
        return new Result(true, kept);
    }

    private static Proposal? Check(
        JsonElement item, IReadOnlyDictionary<string, StatementRef> statements, IReadOnlySet<int> messages)
    {
        if (item.ValueKind != JsonValueKind.Object) return null;
        if (Text(item, "action") is not { } actionText || !SummaryEndpoints.TryParse<SummaryProposalAction>(actionText, out var action))
            return null;
        // Early or Open only: the AI never proposes Confirmed.
        if (Text(item, "group") is not { } groupText || !SummaryEndpoints.TryParse<SummaryGroup>(groupText, out var group)
            || group == SummaryGroup.Confirmed) return null;

        if (!item.TryGetProperty("text", out var textElement) || textElement.ValueKind != JsonValueKind.Object) return null;
        var raw = new Dictionary<string, string?>();
        foreach (var language in Languages.All)
            raw[language] = textElement.TryGetProperty(language, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString() : null;
        var texts = SummaryChanges.CleanTexts(raw, out _);
        if (texts is null) return null;

        StatementRef? target = null;
        if (action == SummaryProposalAction.Reword)
        {
            if (Text(item, "statement") is not { } reference || !statements.TryGetValue(reference, out target)
                || target.Group == SummaryGroup.Confirmed) return null;
        }

        var cited = new List<int>();
        if (item.TryGetProperty("messages", out var numbers))
        {
            if (numbers.ValueKind != JsonValueKind.Array) return null;
            foreach (var number in numbers.EnumerateArray())
            {
                if (number.ValueKind != JsonValueKind.Number || !number.TryGetInt32(out var n) || !messages.Contains(n)) return null;
                if (!cited.Contains(n)) cited.Add(n);
            }
        }
        if (action == SummaryProposalAction.Add && cited.Count == 0) return null;

        return new Proposal(action, group, texts, target, cited);
    }

    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    // The JSON inside a ```json (or plain ```) fence, else the text as it is.
    private static string StripFence(string output)
    {
        var text = output.Trim();
        if (!text.StartsWith("```")) return text;
        var firstLineEnd = text.IndexOf('\n');
        if (firstLineEnd < 0) return text;
        var body = text[(firstLineEnd + 1)..];
        var close = body.LastIndexOf("```", StringComparison.Ordinal);
        return (close >= 0 ? body[..close] : body).Trim();
    }
}

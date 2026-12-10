using System.Text.Json;
using IdeaDiscovery.Api.Data;

namespace IdeaDiscovery.Api.Specialists;

// The one place that reads a specialist's answer. The answer is JSON, optionally inside a ```json
// fence, in the shape the prompt asks for. Anything else fails the whole answer (the run is
// Failed invalid_output). Nothing the model writes is trusted: kinds and languages must be on
// their lists, texts are capped, and an evidence line citing a message number the run did not send
// is dropped while the rest stays. The stored result is rebuilt from the checked parts, so no
// extra field the model made up is kept.
public static class SpecialistOutput
{
    public const int MaxShortText = 600;
    public const int MaxExplanation = 1500;
    public const int MaxEvidence = 3;

    public static readonly IReadOnlyList<string> AmbiguityKinds = ["disagreement", "exception", "own_correction", "background"];
    public static readonly IReadOnlyList<string> ActionKinds = ["question", "recap", "acknowledge", "none"];
    public static readonly IReadOnlyList<string> Whens = ["now", "later"];

    // Valid is false when the answer is not the agreed shape. Json is the checked result as it is
    // stored and read; Cited the message numbers its evidence rests on, each one a number sent.
    public sealed record Result(bool Valid, string? Json, List<int> Cited);

    private static readonly Result Invalid = new(false, null, []);

    // `messages`: the numbers of the messages the run sent to the model.
    public static Result Parse(AgentRole role, string? output, IReadOnlySet<int> messages)
    {
        JsonElement root;
        try
        {
            using var document = JsonDocument.Parse(StripFence(output ?? ""));
            if (document.RootElement.ValueKind != JsonValueKind.Object) return Invalid;
            root = document.RootElement.Clone();
        }
        catch (JsonException) { return Invalid; }

        return role == AgentRole.ClarityReviewer ? ParseReviewer(root, messages) : ParseDomain(root);
    }

    private static Result ParseReviewer(JsonElement root, IReadOnlySet<int> messages)
    {
        if (Required(root, "finding") is not { } finding || Required(root, "why") is not { } why) return Invalid;
        if (!Optional(root, "caution", out var caution) || !Optional(root, "interviewerIssue", out var issue)) return Invalid;

        if (!root.TryGetProperty("evidence", out var evidenceList) || evidenceList.ValueKind != JsonValueKind.Array) return Invalid;
        var evidence = new List<object>();
        var cited = new List<int>();
        foreach (var item in evidenceList.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) return Invalid;
            if (!item.TryGetProperty("message", out var number) || number.ValueKind != JsonValueKind.Number
                || !number.TryGetInt32(out var n)) return Invalid;
            if (Required(item, "point") is not { } point) return Invalid;
            // A number the run did not send is dropped, not trusted.
            if (!messages.Contains(n) || cited.Contains(n) || evidence.Count == MaxEvidence) continue;
            cited.Add(n);
            evidence.Add(new { message = n, point });
        }

        object? ambiguity = null;
        if (root.TryGetProperty("ambiguity", out var amb) && amb.ValueKind != JsonValueKind.Null)
        {
            if (amb.ValueKind != JsonValueKind.Object) return Invalid;
            if (Text(amb, "kind") is not { } kind || !AmbiguityKinds.Contains(kind) || Required(amb, "text") is not { } ambText)
                return Invalid;
            ambiguity = new { kind, text = ambText };
        }

        if (!root.TryGetProperty("nextAction", out var action) || action.ValueKind != JsonValueKind.Object) return Invalid;
        if (Text(action, "kind") is not { } actionKind || !ActionKinds.Contains(actionKind)) return Invalid;
        if (Text(action, "when") is not { } when || !Whens.Contains(when)) return Invalid;
        if (!Optional(action, "text", out var actionText, MaxExplanation)) return Invalid;
        if (!Optional(action, "language", out var language, 8) || (language is not null && !Languages.IsSupported(language))) return Invalid;
        // A question or a recap is its words and the language they are in.
        if (actionKind is "question" or "recap" && (actionText is null || language is null)) return Invalid;

        var json = JsonSerializer.Serialize(new
        {
            finding, evidence, ambiguity, interviewerIssue = issue,
            nextAction = new { kind = actionKind, text = actionText, language, when },
            why, caution,
        });
        return new Result(true, json, cited);
    }

    private static Result ParseDomain(JsonElement root)
    {
        if (Required(root, "explanation", MaxExplanation) is not { } explanation || Required(root, "question") is not { } question
            || Text(root, "language") is not { } language || !Languages.IsSupported(language)) return Invalid;
        return new Result(true, JsonSerializer.Serialize(new { explanation, question, language }), []);
    }

    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    // A string that is there, not blank and within the cap; otherwise null.
    private static string? Required(JsonElement item, string name, int max = MaxShortText)
    {
        var value = Text(item, name)?.Trim();
        return string.IsNullOrEmpty(value) || value.Length > max ? null : value;
    }

    // A property that is missing or null (null result), or a string within the cap. False when it
    // is anything else, blank or too long.
    private static bool Optional(JsonElement item, string name, out string? value, int max = MaxShortText)
    {
        value = null;
        if (!item.TryGetProperty(name, out var found) || found.ValueKind == JsonValueKind.Null) return true;
        value = Required(item, name, max);
        return value is not null;
    }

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

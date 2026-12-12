using System.Text.Json;
using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Outputs;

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
    public const int MaxSaid = 8;
    public const int MaxNotes = 5;

    public static readonly IReadOnlyList<string> AmbiguityKinds = ["disagreement", "exception", "own_correction", "background"];
    public static readonly IReadOnlyList<string> ActionKinds = ["question", "recap", "acknowledge", "none"];
    public static readonly IReadOnlyList<string> Whens = ["now", "later"];

    // Valid is false when the answer is not the agreed shape. Json is the checked result as it is
    // stored and read; Cited the message numbers its evidence rests on, each one a number sent.
    public sealed record Result(bool Valid, string? Json, List<int> Cited);

    private static readonly Result Invalid = new(false, null, []);

    // `messages`: the numbers of the messages a result may cite. `task`: the output the
    // run was asked to draft, if any.
    public static Result Parse(AgentRole role, string? output, IReadOnlySet<int> messages, DraftTask? task = null)
    {
        JsonElement root;
        try
        {
            using var document = JsonDocument.Parse(StripFence(output ?? ""));
            if (document.RootElement.ValueKind != JsonValueKind.Object) return Invalid;
            root = document.RootElement.Clone();
        }
        catch (JsonException) { return Invalid; }

        if (task is not null) return ParseDraft(root, messages, task);
        return role switch
        {
            AgentRole.ClarityReviewer => ParseReviewer(root, messages),
            AgentRole.DomainSpecialist => ParseDomain(root),
            _ => Invalid, // a drafting role with no output to draft
        };
    }

    // A draft of one output (checked and normalised exactly as Burak's own save is) and, for him
    // only, what it rests on: what was said (with message numbers), inferred and still open.
    private static Result ParseDraft(JsonElement root, IReadOnlySet<int> messages, DraftTask task)
    {
        if (!root.TryGetProperty("said", out var saidList) || saidList.ValueKind != JsonValueKind.Array
            || saidList.GetArrayLength() > MaxSaid) return Invalid;
        var said = new List<object>();
        var cited = new List<int>();
        foreach (var item in saidList.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) return Invalid;
            if (!item.TryGetProperty("message", out var number) || number.ValueKind != JsonValueKind.Number
                || !number.TryGetInt32(out var n)) return Invalid;
            if (Required(item, "point") is not { } point) return Invalid;
            // A number that may not be cited (not sent, or the assistant's own) is dropped.
            if (!messages.Contains(n)) continue;
            if (!cited.Contains(n)) cited.Add(n);
            said.Add(new { message = n, point });
        }
        if (Notes(root, "inferred") is not { } inferred || Notes(root, "open") is not { } open) return Invalid;

        object? draft = task.Kind switch
        {
            OutputKind.IdeaSnapshot => new { text = Property(root, "text") },
            OutputKind.NextGuide => new
            {
                conversationNumber = task.Conversation,
                topic = Property(root, "topic"),
                questions = Property(root, "questions"),
            },
            OutputKind.JobFlow => new { steps = Property(root, "steps") },
            _ => Cards(root),
        };
        if (draft is null || OutputContent.Normalise(task.Kind, JsonSerializer.SerializeToElement(draft)) is not { } content
            || !SaysSomething(task.Kind, content)) return Invalid;

        return new Result(true, JsonSerializer.Serialize(new
        {
            output = OutputContent.Slug(task.Kind),
            conversation = task.Conversation,
            content = JsonSerializer.Deserialize<JsonElement>(content),
            said, inferred, open,
        }), cited);
    }

    // A comparison's cards without any link the model sent: only Burak adds one.
    private static object? Cards(JsonElement root)
    {
        if (!root.TryGetProperty("cards", out var list) || list.ValueKind != JsonValueKind.Array
            || list.EnumerateArray().Any(card => card.ValueKind != JsonValueKind.Object)) return null;
        return new { cards = list.EnumerateArray().Select(c => new { label = Property(c, "label"), how = Property(c, "how") }) };
    }

    // Empty content means "removed" when Burak saves it; a draft must say something.
    public static bool SaysSomething(OutputKind kind, string content) => kind switch
    {
        OutputKind.IdeaSnapshot => !OutputContent.Read<OutputContent.Snapshot>(content).IsEmpty,
        OutputKind.NextGuide => OutputContent.Read<OutputContent.Guide>(content) is { IsEmpty: false, Questions.Count: > 0 },
        OutputKind.JobFlow => OutputContent.Read<OutputContent.JobFlowOut>(content).Steps.Count > 0,
        _ => OutputContent.HasCards(content),
    };

    private static JsonElement? Property(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) ? value : null;

    // A list of short plain lines; null when it is not one.
    private static List<string>? Notes(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var list) || list.ValueKind != JsonValueKind.Array
            || list.GetArrayLength() > MaxNotes) return null;
        var notes = new List<string>();
        foreach (var entry in list.EnumerateArray())
        {
            var note = entry.ValueKind == JsonValueKind.String ? entry.GetString()!.Trim() : "";
            if (note.Length == 0 || note.Length > MaxShortText) return null;
            notes.Add(note);
        }
        return notes;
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

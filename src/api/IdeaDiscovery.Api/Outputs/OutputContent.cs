using System.Text.Json;
using System.Text.Json.Serialization;
using IdeaDiscovery.Api.Data;

namespace IdeaDiscovery.Api.Outputs;

// What an output version holds, parsed into typed records where it comes in and stored as
// normalised JSON (trimmed, every language in the registry's order, nothing extra), so equal
// content is equal text. A bilingual field is an object with one entry per language in
// Languages.All, each required; no code here names a language.
public static class OutputContent
{
    public const int MaxSteps = 8;
    public const int MaxWhoLength = 80;
    public const int MaxWhatLength = 200;
    public const int MaxCards = 6;
    public const int MaxLabelLength = 60;
    public const int MaxHowLength = 300;
    public const int MaxUrlLength = 300;
    public const int MaxSnapshotLength = 600;
    public const int MaxTopicLength = 120;
    public const int MaxQuestions = 3;
    public const int MaxQuestionLength = 200;

    public static readonly IReadOnlyList<string> Icons = ["people", "discussion", "send", "check"];

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    // The route name of each kind; anything else is not an output.
    public static OutputKind? KindOf(string? slug) => slug switch
    {
        "job-flow" => OutputKind.JobFlow,
        "similar-businesses" => OutputKind.SimilarBusinesses,
        "idea-snapshot" => OutputKind.IdeaSnapshot,
        "next-guide" => OutputKind.NextGuide,
        _ => null,
    };

    public static string Slug(OutputKind kind) => kind switch
    {
        OutputKind.JobFlow => "job-flow",
        OutputKind.SimilarBusinesses => "similar-businesses",
        OutputKind.IdeaSnapshot => "idea-snapshot",
        OutputKind.NextGuide => "next-guide",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private sealed record StepIn(Dictionary<string, string?>? Who, Dictionary<string, string?>? What, bool? Unknown, string? Icon);
    private sealed record JobFlowIn(List<StepIn?>? Steps);
    private sealed record CardIn(Dictionary<string, string?>? Label, Dictionary<string, string?>? How, string? Url);
    private sealed record CardsIn(List<CardIn?>? Cards);

    public sealed record StepOut(Dictionary<string, string> Who, Dictionary<string, string> What, bool Unknown, string Icon);
    public sealed record JobFlowOut(List<StepOut> Steps);
    private sealed record CardOut(Dictionary<string, string> Label, Dictionary<string, string> How, string? Url);
    private sealed record CardsOut(List<CardOut> Cards);

    private sealed record SnapshotIn(Dictionary<string, string?>? Text);
    private sealed record GuideIn(int? ConversationNumber, Dictionary<string, string?>? Topic, List<Dictionary<string, string?>?>? Questions);

    // As stored. An empty text, or an empty topic (which has no questions), means it was removed.
    public sealed record Snapshot(Dictionary<string, string> Text)
    {
        [JsonIgnore]
        public bool IsEmpty => Text.Values.All(string.IsNullOrEmpty);
    }

    public sealed record Guide(int ConversationNumber, Dictionary<string, string> Topic, List<Dictionary<string, string>> Questions)
    {
        [JsonIgnore]
        public bool IsEmpty => Topic.Values.All(string.IsNullOrEmpty);
    }

    public static bool HasCards(string json) => Read<CardsOut>(json).Cards.Count > 0;

    // Reads stored content, which Normalise wrote.
    public static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, Json)!;

    // The normalised JSON of the content, or null when anything in it is refused.
    public static string? Normalise(OutputKind kind, JsonElement body)
    {
        try
        {
            return kind switch
            {
                OutputKind.JobFlow => JobFlow(body.Deserialize<JobFlowIn>(Json)),
                OutputKind.SimilarBusinesses => Cards(body.Deserialize<CardsIn>(Json)),
                OutputKind.IdeaSnapshot => IdeaSnapshot(body.Deserialize<SnapshotIn>(Json)),
                OutputKind.NextGuide => NextGuide(body.Deserialize<GuideIn>(Json)),
                _ => null,
            };
        }
        catch (JsonException) { return null; }
    }

    private static string? JobFlow(JobFlowIn? body)
    {
        if (body?.Steps is not { Count: <= MaxSteps } steps) return null;
        var clean = new List<StepOut>();
        foreach (var step in steps)
        {
            if (step is null || !Icons.Contains(step.Icon ?? "")) return null;
            var who = Bilingual(step.Who, MaxWhoLength);
            var what = Bilingual(step.What, MaxWhatLength);
            if (who is null || what is null) return null;
            clean.Add(new StepOut(who, what, step.Unknown ?? false, step.Icon!));
        }
        return JsonSerializer.Serialize(new JobFlowOut(clean), Json);
    }

    private static string? Cards(CardsIn? body)
    {
        if (body?.Cards is not { Count: <= MaxCards } cards) return null;
        var clean = new List<CardOut>();
        foreach (var card in cards)
        {
            if (card is null) return null;
            var label = Bilingual(card.Label, MaxLabelLength);
            var how = Bilingual(card.How, MaxHowLength);
            if (label is null || how is null) return null;
            var url = card.Url?.Trim();
            if (string.IsNullOrEmpty(url)) url = null;
            else if (!IsHttpsUrl(url)) return null;
            clean.Add(new CardOut(label, how, url));
        }
        return JsonSerializer.Serialize(new CardsOut(clean), Json);
    }

    private static string? IdeaSnapshot(SnapshotIn? body)
    {
        if (body?.Text is null) return null;
        var text = Empty(body.Text) ?? Bilingual(body.Text, MaxSnapshotLength);
        return text is null ? null : JsonSerializer.Serialize(new Snapshot(text), Json);
    }

    // Whether a guide may be for this conversation number is the endpoint's to check.
    private static string? NextGuide(GuideIn? body)
    {
        if (body?.ConversationNumber is not { } number || number < 1) return null;
        if (body.Topic is null || body.Questions is not { Count: <= MaxQuestions } raw) return null;
        // Only a guide with no questions may have an empty topic: that removes it.
        var topic = (raw.Count == 0 ? Empty(body.Topic) : null) ?? Bilingual(body.Topic, MaxTopicLength);
        if (topic is null) return null;
        var questions = new List<Dictionary<string, string>>();
        foreach (var question in raw)
        {
            if (Bilingual(question, MaxQuestionLength) is not { } clean) return null;
            questions.Add(clean);
        }
        return JsonSerializer.Serialize(new Guide(number, topic, questions), Json);
    }

    // An empty text in every language, when nothing is written in any; otherwise null.
    private static Dictionary<string, string>? Empty(Dictionary<string, string?> raw) =>
        Languages.All.All(language => raw.TryGetValue(language, out var value) && value?.Trim() == "")
            ? Languages.All.ToDictionary(language => language, _ => "")
            : null;

    // One trimmed, non-empty line per language in the registry, in its order; null otherwise.
    private static Dictionary<string, string>? Bilingual(Dictionary<string, string?>? raw, int max)
    {
        var texts = new Dictionary<string, string>();
        foreach (var language in Languages.All)
        {
            string? value = null;
            raw?.TryGetValue(language, out value);
            var text = value?.Trim();
            if (string.IsNullOrEmpty(text) || text.Length > max || text.Any(char.IsControl)) return null;
            texts[language] = text;
        }
        return texts;
    }

    private static bool IsHttpsUrl(string url) =>
        url.Length <= MaxUrlLength && !url.Any(c => char.IsControl(c) || char.IsWhiteSpace(c))
        && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.Host.Length > 0;
}

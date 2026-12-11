using System.Text.Json;
using System.Text.RegularExpressions;

namespace IdeaDiscovery.Api.Lead;

// The short multiple-choice options of a question (PRD R16, A13), judged in one place: the
// block the Lead may end its text with, and the options Burak sends when he edits them.
//
//   <options>
//   - en: Collect from the cook | tr: Aşçıdan alır
//   - en: Delivered to the door | tr: Kapıya getirilir
//   </options>
//
// One line per option, one `code: text` pair per language in Languages.All, all required.
// 2 to 5 options, each text trimmed, 1 to 80 characters, no control characters. A block of
// the wrong shape gives no options: the draft is a plain question. The app adds "Something
// else" and "Not decided" itself; they are never part of these options.
public static partial class LeadOptions
{
    public const int MinCount = 2;
    public const int MaxCount = 5;
    public const int MaxLength = 80;

    // An option is its text by language code.

    // The text without its options block (the block is removed whatever its shape), and
    // the options when the block was well formed.
    public static (string Text, List<Dictionary<string, string>>? Options) Split(string text)
    {
        var match = BlockPattern().Match(text);
        if (!match.Success) return (text, null);
        var stripped = (text[..match.Index] + text[(match.Index + match.Length)..]).Trim();
        var options = match.Groups[1].Success ? ParseLines(match.Groups[1].Value) : null;
        return (stripped, options);
    }

    // Burak's edited options, or the model's: the checked, trimmed list, or null when it is
    // not 2 to 5 options each with every language. Extra keys are refused.
    public static List<Dictionary<string, string>>? Validate(IReadOnlyList<IReadOnlyDictionary<string, string>> options)
    {
        if (options.Count is < MinCount or > MaxCount) return null;
        var result = new List<Dictionary<string, string>>();
        foreach (var option in options)
        {
            if (option.Count != Languages.All.Count) return null;
            var clean = new Dictionary<string, string>();
            foreach (var code in Languages.All)
            {
                if (!option.TryGetValue(code, out var raw)) return null;
                var value = raw?.Trim();
                if (string.IsNullOrEmpty(value) || value.Length > MaxLength || value.Any(char.IsControl)) return null;
                clean[code] = value;
            }
            result.Add(clean);
        }
        return result;
    }

    // The body of an approval's `options`: an array of objects with a string per language.
    // Null for an array of the wrong shape or kind of value.
    public static List<Dictionary<string, string>>? FromJsonElement(JsonElement array)
    {
        if (array.ValueKind != JsonValueKind.Array) return null;
        var options = new List<IReadOnlyDictionary<string, string>>();
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) return null;
            var texts = new Dictionary<string, string>();
            foreach (var property in item.EnumerateObject())
            {
                if (property.Value.ValueKind != JsonValueKind.String) return null;
                texts[property.Name] = property.Value.GetString()!;
            }
            options.Add(texts);
        }
        return Validate(options);
    }

    public static string? ToJson(IReadOnlyList<Dictionary<string, string>>? options) =>
        options is null ? null : JsonSerializer.Serialize(options);

    // The stored options of a draft; null when none or when the stored text cannot be read.
    public static List<Dictionary<string, string>>? FromJson(string? json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try { return JsonSerializer.Deserialize<List<Dictionary<string, string>>>(json); }
        catch (JsonException) { return null; }
    }

    private static List<Dictionary<string, string>>? ParseLines(string block)
    {
        var options = new List<IReadOnlyDictionary<string, string>>();
        foreach (var raw in block.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (!line.StartsWith('-')) return null;
            var texts = new Dictionary<string, string>();
            foreach (var part in line[1..].Split('|'))
            {
                var colon = part.IndexOf(':');
                if (colon <= 0) return null;
                var code = part[..colon].Trim();
                if (!Languages.IsSupported(code) || !texts.TryAdd(code, part[(colon + 1)..])) return null;
            }
            options.Add(texts);
        }
        return Validate(options);
    }

    // An opening tag with its closing tag; an opening tag alone takes the rest of the text.
    [GeneratedRegex(@"<options>(?:(.*?)</options>|.*$)", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex BlockPattern();
}

using System.Text.RegularExpressions;

namespace IdeaDiscovery.Api.Lead;

// Whether a message calls the Lead by name. Only "@Lead" counts, in any case, as a
// word of its own: "@Leader", "@Leadership" and "x@Lead" do not. Any other "@name"
// summons nothing.
public static partial class LeadMention
{
    public static bool Calls(string text) => Pattern().IsMatch(text);

    [GeneratedRegex(@"(?<![\p{L}\p{N}])@lead(?![\p{L}\p{N}_])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}

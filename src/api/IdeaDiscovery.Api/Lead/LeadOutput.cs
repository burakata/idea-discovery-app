using IdeaDiscovery.Api.Data;

namespace IdeaDiscovery.Api.Lead;

// What the model's text may be, judged in one place.
public static class LeadOutput
{
    public const string NoReplyToken = "NO_PUBLIC_REPLY";

    // The Lead's way of staying silent. Case and backslashes are ignored, so
    // "No_Public_Reply" and a markdown-escaped "NO\_PUBLIC\_REPLY" count too: such
    // text is never published, in any mode.
    public static bool IsNoReply(string text) =>
        text.Replace("\\", "").Contains(NoReplyToken, StringComparison.OrdinalIgnoreCase);

    // The Lead's private consult: its whole output is one line, "CONSULT <specialist>: <reason>".
    // The marker is never a message. Parse reads it strictly; HasConsult is the wider net that
    // keeps any text carrying it (anywhere, however written) from ever being posted.
    private static readonly System.Text.RegularExpressions.Regex Strict = new(
        @"^CONSULT (clarity-reviewer|domain-specialist): ([^\r\n]{1,500})$",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex Wide = new(
        @"CONSULT\s+(clarity|domain)[-_ ]?(reviewer|specialist)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    public static (AgentRole Role, string Reason)? ParseConsult(string text)
    {
        var match = Strict.Match(text.Trim());
        if (!match.Success) return null;
        var reason = match.Groups[2].Value.Trim();
        if (reason.Length == 0 || reason.Any(char.IsControl)) return null;
        return (match.Groups[1].Value == "clarity-reviewer" ? AgentRole.ClarityReviewer : AgentRole.DomainSpecialist, reason);
    }

    public static bool HasConsult(string text) => Wide.IsMatch(text.Replace("\\", ""));
}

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
}

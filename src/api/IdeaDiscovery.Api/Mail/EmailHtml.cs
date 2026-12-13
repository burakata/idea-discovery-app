using System.Net;
using System.Text;

namespace IdeaDiscovery.Api.Mail;

// Keep the layout inline for mail clients. Only the unfilled template can select
// the button or code style. Values (including the URL) are encoded as data.
internal static class EmailHtml
{
    public static string Render(string language, string template, string link, Func<string, string> fill)
    {
        var content = new StringBuilder();
        foreach (var paragraph in template.TrimEnd().Split("\n\n"))
        {
            const string buttonSuffix = "\n{link}";
            if (paragraph.EndsWith(buttonSuffix, StringComparison.Ordinal))
            {
                var label = WebUtility.HtmlEncode(fill(paragraph[..^buttonSuffix.Length]));
                content.AppendLine($"""
                    <p style="margin:24px 0">
                    <a href="{WebUtility.HtmlEncode(link)}" style="display:inline-block;background:#2563c4;color:#ffffff;border-radius:8px;padding:12px 24px;font-weight:bold;text-decoration:none">{label}</a>
                    </p>
                    """);
                continue;
            }

            var text = WebUtility.HtmlEncode(fill(paragraph));
            if (content.Length == 0)
                content.AppendLine($"<h1 style=\"font-size:24px;line-height:32px;margin:0 0 16px\">{text}</h1>");
            else if (paragraph == "{code}")
                content.AppendLine($"<p dir=\"ltr\" style=\"display:inline-block;margin:0 0 24px;padding:12px 20px;background:#eaf2ff;border-radius:8px;font:bold 28px/36px monospace;letter-spacing:5px\">{text}</p>");
            else
                content.AppendLine($"<p style=\"margin:0 0 16px\">{text}</p>");
        }

        return $"""
            <!doctype html>
            <html lang="{language}">
            <head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"></head>
            <body style="margin:0;background:#f5f7fb;font:16px/24px Arial,sans-serif;color:#17243a">
            <table role="presentation" width="100%" cellspacing="0" cellpadding="0"><tr><td align="center" style="padding:24px 12px">
            <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="max-width:560px;text-align:left">
            <tr><td style="background:#111f36;color:#ffffff;padding:16px 24px;border-radius:16px 16px 0 0;font-weight:bold">Idea Discovery Rooms</td></tr>
            <tr><td style="background:#ffffff;padding:24px 24px 8px;border:1px solid #e3e9f2;border-radius:0 0 16px 16px;overflow-wrap:anywhere">
            {content}
            </td></tr></table>
            </td></tr></table>
            </body></html>
            """;
    }
}

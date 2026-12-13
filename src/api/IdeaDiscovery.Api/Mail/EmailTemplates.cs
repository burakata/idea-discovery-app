using System.Text.RegularExpressions;
using IdeaDiscovery.Api.Auth;
using IdeaDiscovery.Api.Notifications;

namespace IdeaDiscovery.Api.Mail;

// The email texts, loaded from Mail/Templates at startup. One file per email and
// language, named <email>.<language>.txt. Owner-facing, so follow .claude/skills/ui-copy.
// The sign-in emails hold no names; the invitation emails name the person, Burak
// and the project. The names and the project title are Burak's own entries and
// none of them can hold a line break.
//
// File format: the first line is "Subject: ...", then a blank line, then the body.
// The body is the plain version. In the HTML version the first paragraph is
// the greeting, the line above {link} labels the button and {code} stands alone.
// Adding a language means adding its files and its entry in Languages.All.
public sealed partial class EmailTemplates
{
    public const string SignIn = "sign-in";
    public const string SignInLinkOnly = "sign-in-link";
    public const string Invitation = "invitation";
    public const string Added = "added";
    public const string NotifyOwner = "notify-owner";
    public const string NotifySummary = "notify-summary";
    public const string NotifyConsultant = "notify-consultant";
    public static readonly IReadOnlyList<string> Names = [SignIn, SignInLinkOnly, Invitation, Added, NotifyOwner, NotifySummary, NotifyConsultant];

    private const string SubjectPrefix = "Subject: ";

    private readonly Dictionary<(string Name, string Language), Template> _templates = [];

    private sealed record Template(string Subject, string Body);

    [GeneratedRegex(@"\{(\w+)\}")]
    private static partial Regex PlaceholderPattern();

    // Throws InvalidOperationException, saying what is wrong, when a supported
    // language has no template or its placeholders differ from the English one.
    public EmailTemplates(string directory)
    {
        foreach (var name in Names)
            foreach (var language in Languages.All)
            {
                var path = Path.Combine(directory, $"{name}.{language}.txt");
                if (!File.Exists(path))
                    throw new InvalidOperationException(
                        $"The email template \"{name}\" is missing for language \"{language}\". Add {path}.");
                _templates[(name, language)] = Parse(path);
            }

        foreach (var name in Names)
        {
            var expected = Placeholders(_templates[(name, Languages.Default)]);
            foreach (var language in Languages.All.Where(l => l != Languages.Default))
            {
                var actual = Placeholders(_templates[(name, language)]);
                if (!expected.SetEquals(actual))
                    throw new InvalidOperationException(
                        $"The email template \"{name}\" for language \"{language}\" must use the same placeholders as "
                        + $"the {Languages.Default} one. Expected {{{string.Join("}, {", expected.Order())}}}, "
                        + $"found {{{string.Join("}, {", actual.Order())}}}.");
            }
        }
    }

    // The templates are copied next to the build output.
    public static EmailTemplates LoadFromBuildOutput() =>
        new(Path.Combine(AppContext.BaseDirectory, "Mail", "Templates"));

    // An unsupported language gets the English email.
    private (string Subject, EmailBody Body) Render(string name, string? language, IReadOnlyDictionary<string, string> values)
    {
        var resolved = Languages.Resolve(language);
        var template = _templates[(name, resolved)];
        var subject = Fill(template.Subject, values).ReplaceLineEndings(" ");
        var text = Fill(template.Body, values);
        var html = EmailHtml.Render(resolved, template.Body, values["link"], paragraph => Fill(paragraph, values));
        return (subject, new EmailBody(text, html));
    }

    // Without a code, the email that offers the link alone.
    public (string Subject, EmailBody Body) RenderSignIn(string? language, string link, string? code) =>
        Render(code is null ? SignInLinkOnly : SignIn, language, new Dictionary<string, string>
        {
            ["link"] = link,
            ["code"] = code ?? "",
            ["codeMinutes"] = ((int)SignInLinks.CodeLifetime.TotalMinutes).ToString(),
            ["minutes"] = Minutes,
        });

    // An invitation for a person with no account yet.
    public (string Subject, EmailBody Body) RenderInvitation(
        string? language, string name, string inviter, string project, string link) =>
        Render(Invitation, language, new Dictionary<string, string>
        {
            ["name"] = name, ["inviter"] = inviter, ["project"] = project, ["link"] = link,
            ["days"] = ((int)SignInLinks.InvitationLifetime.TotalDays).ToString(),
        });

    // For someone who already had an account: they are in the project now, and
    // the link only signs them in.
    public (string Subject, EmailBody Body) RenderAdded(
        string? language, string name, string inviter, string project, string link) =>
        Render(Added, language, new Dictionary<string, string>
        {
            ["name"] = name, ["inviter"] = inviter, ["project"] = project, ["link"] = link,
            ["minutes"] = Minutes,
        });

    // "Something is waiting for you" (R21). Holds the project's title and its address, never a sign-in
    // link and never anything a person wrote.
    public (string Subject, EmailBody Body) RenderNotification(
        NotificationAudience audience, string? language, string name, string project, string link) =>
        Render(audience switch
        {
            NotificationAudience.Consultant => NotifyConsultant,
            NotificationAudience.OwnerDiscussion => NotifyOwner,
            NotificationAudience.OwnerSummary => NotifySummary,
            _ => throw new ArgumentOutOfRangeException(nameof(audience)),
        }, language, new Dictionary<string, string>
        {
            ["name"] = name, ["project"] = project, ["link"] = link,
        });

    private static string Minutes => ((int)SignInLinks.SignInLifetime.TotalMinutes).ToString();

    // One pass, so a value that contains braces is never expanded again.
    private static string Fill(string text, IReadOnlyDictionary<string, string> values) =>
        PlaceholderPattern().Replace(text, m => values.TryGetValue(m.Groups[1].Value, out var value)
            ? value
            : throw new InvalidOperationException($"No value for the placeholder {{{m.Groups[1].Value}}}."));

    private static HashSet<string> Placeholders(Template t) =>
        PlaceholderPattern().Matches(t.Subject + "\n" + t.Body).Select(m => m.Groups[1].Value).ToHashSet();

    private static Template Parse(string path)
    {
        // Line endings may differ by checkout; the sent text always uses \n.
        var text = File.ReadAllText(path).TrimStart('﻿').Replace("\r\n", "\n");
        var split = text.IndexOf("\n\n", StringComparison.Ordinal);
        if (!text.StartsWith(SubjectPrefix, StringComparison.Ordinal) || split < 0)
            throw new InvalidOperationException(
                $"The email template {path} must start with \"Subject: ...\", then a blank line, then the body.");
        var subject = text[SubjectPrefix.Length..split];
        var body = text[(split + 2)..];
        if (subject.Contains('\n') || subject.Contains("{link}") || subject.Contains("{code}"))
            throw new InvalidOperationException($"The email template {path} needs a single subject line without credentials.");
        if (!body.Contains("\n{link}\n") || body.Contains("\n\n{link}"))
            throw new InvalidOperationException($"The email template {path} needs a button label immediately above {{link}}.");
        return new Template(subject, body);
    }
}

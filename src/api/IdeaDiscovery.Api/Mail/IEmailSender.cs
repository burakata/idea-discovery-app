namespace IdeaDiscovery.Api.Mail;

// Both versions come from the same template and may contain credentials.
public sealed record EmailBody(string Text, string Html)
{
    public override string ToString() => "[email body]";
}

public interface IEmailSender
{
    Task SendAsync(string to, string subject, EmailBody body, CancellationToken cancellationToken);
}

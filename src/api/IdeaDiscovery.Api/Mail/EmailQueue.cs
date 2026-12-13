using System.Text.RegularExpressions;
using System.Threading.Channels;

namespace IdeaDiscovery.Api.Mail;

// The dispatcher looks up the people, so a request takes the same time whatever it finds.
public abstract record EmailJob;

// Only room routes may survive sign-in. Reject redirects, extra parameters and
// encoded characters before queuing anything supplied by a signed-out browser.
public sealed record SignInDestination(Guid ProjectId, string Path)
{
    public static SignInDestination? Parse(string? path)
    {
        if (path is null || path.Length > 80) return null;
        var match = Regex.Match(path, @"\A/projects/([0-9a-fA-F-]{36})(?:/summary|/discussion(?:\?c=([1-9][0-9]*))?)?\z");
        if (!match.Success || !Guid.TryParseExact(match.Groups[1].Value, "D", out var projectId)
            || (match.Groups[2].Success && !int.TryParse(match.Groups[2].Value, out _))) return null;
        return new SignInDestination(projectId, path);
    }
}

// A sign-in link request: the normalised email and the caller's IP. Whether the
// email is known, the limit, the link and the email itself are all handled by
// the dispatcher, so the request takes the same time for everyone.
public sealed record SignInLinkRequest(string Email, string? Ip, SignInDestination? Destination = null) : EmailJob;

// Email a new person an invitation link, if the invitation is still open.
public sealed record InvitationEmail(Guid InvitationId) : EmailJob;

// Tell an existing account it was added to a project, with a sign-in link, if
// it is still a member.
public sealed record AddedEmail(Guid UserId, Guid ProjectId, Guid AddedById) : EmailJob;

// Tell a member that something waits for them in a project (R21), if it still does. The dispatcher
// re-checks the rules and claims the email before it sends, so a job is safe to queue twice.
public sealed record NotificationEmail(Guid UserId, Guid ProjectId) : EmailJob;

// In-process queue. A job lost in a restart is simply asked for again.
public sealed class EmailQueue
{
    public const int DefaultCapacity = 1000;

    private readonly Channel<EmailJob> _channel;
    private int _unfinished;

    public EmailQueue() : this(DefaultCapacity) { }

    // A small capacity lets a test fill the queue.
    public EmailQueue(int capacity)
    {
        // Wait, not DropWrite: with DropWrite TryWrite answers true while it
        // drops the job, so a full queue could never be told to the caller.
        _channel = Channel.CreateBounded<EmailJob>(
            new BoundedChannelOptions(capacity) { FullMode = BoundedChannelFullMode.Wait });
    }

    // Jobs queued or being handled. Tests wait for it to reach zero.
    public int Unfinished => Volatile.Read(ref _unfinished);

    // False when the queue is full; the job is then not queued.
    public bool Enqueue(EmailJob job)
    {
        Interlocked.Increment(ref _unfinished);
        if (_channel.Writer.TryWrite(job)) return true;
        Interlocked.Decrement(ref _unfinished);
        return false;
    }

    public void Finished() => Interlocked.Decrement(ref _unfinished);

    public IAsyncEnumerable<EmailJob> ReadAllAsync(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAllAsync(cancellationToken);
}

namespace IdeaDiscovery.Api;

// The operational log lines Burak greps for in `docker compose logs api` (docs/deployment.md,
// "Reading the logs"). One line per outcome, with the event name first and only ids, codes and
// numbers after it. Never the prompt, a reply, message or summary text, a name, an email address,
// a link, a token, an API key or an IP address.
public static partial class OpsLog
{
    // Outcomes of an AI call or an email send.
    public const string Ok = "ok";
    public const string NoReply = "no_reply";
    public const string Failed = "failed";
    public const string CapReached = "cap_reached";

    // The kinds an ai_call line carries.
    public const string LeadDraft = "lead_draft";
    public const string SummaryProposals = "summary_proposals";
    public const string Translation = "translation";
    public const string Specialist = "specialist";

    // The kinds an email_send line carries.
    public const string SignIn = "sign_in";
    public const string Invitation = "invitation";
    public const string Added = "added";
    public const string Notification = "notification";

    // One AI call (or one refused for a cap). Error is the failure code or exception type, "none" when it
    // went well; Status is the provider's HTTP status when it answered with one.
    [LoggerMessage(EventId = 1001, EventName = "ai_call", Message =
        "ai_call {Kind} {Outcome} project={ProjectId} conversation={ConversationId} ref={RefId} model={Model} duration_ms={DurationMs} error={Error} status={Status}")]
    public static partial void AiCall(
        this ILogger log, LogLevel level, string kind, string outcome, Guid? projectId, Guid? conversationId,
        Guid refId, string? model, long durationMs, string error, int? status);

    // One email handed to the sender, with the outcome. UserId is the person it is for, when known.
    // Attempts and Status are what the sender reports (Resend tries up to three times).
    [LoggerMessage(EventId = 1002, EventName = "email_send", Level = LogLevel.Information, Message =
        "email_send {Kind} ok duration_ms={DurationMs} user={UserId}")]
    public static partial void EmailSent(this ILogger log, string kind, long durationMs, Guid? userId);

    [LoggerMessage(EventId = 1006, EventName = "email_send_failed", Level = LogLevel.Warning, Message =
        "email_send {Kind} failed attempt={Attempt} duration_ms={DurationMs} user={UserId} error={Error} status={Status}; the email could not be sent")]
    public static partial void EmailFailed(
        this ILogger log, string kind, int attempt, long durationMs, Guid? userId, string error, int? status);

    [LoggerMessage(EventId = 1003, EventName = "worker_started", Level = LogLevel.Information, Message = "worker_started {Worker}")]
    public static partial void WorkerStarted(this ILogger log, string worker);

    [LoggerMessage(EventId = 1004, EventName = "worker_stopped", Level = LogLevel.Information, Message = "worker_stopped {Worker}")]
    public static partial void WorkerStopped(this ILogger log, string worker);

    [LoggerMessage(EventId = 1005, EventName = "worker_crashed", Level = LogLevel.Critical, Message = "worker_crashed {Worker} error={Error}")]
    public static partial void WorkerCrashed(this ILogger log, string worker, string error);

    // A worker's whole run: logs its start and stop, and a crash by exception type only
    // (the stack and message could hold what people wrote). A crash is rethrown, so the host still stops
    // and Docker restarts the app, as before.
    public static async Task RunWorkerAsync(ILogger log, string worker, Func<Task> run)
    {
        log.WorkerStarted(worker);
        try { await run(); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { log.WorkerCrashed(worker, ex.GetType().Name); throw; }
        log.WorkerStopped(worker);
    }

    // Milliseconds since a Stopwatch timestamp (real time).
    public static long Since(long timestamp) => (long)System.Diagnostics.Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds;
}

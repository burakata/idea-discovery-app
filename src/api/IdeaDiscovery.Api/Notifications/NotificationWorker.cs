using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Mail;

namespace IdeaDiscovery.Api.Notifications;

// Every few minutes, finds who is due a "something is waiting for you" email and queues one job
// each. It holds no state: the database says who is due (NotificationRules), and the dispatcher
// re-checks and claims each one before sending, so a restart or an overlapping run can delay an
// email but never repeat it. Logs say what happened, never who or what.
public sealed class NotificationWorker(
    IServiceScopeFactory scopes, EmailQueue queue, TimeProvider clock, ILogger<NotificationWorker> log) : BackgroundService
{
    // Real time, so it works whatever the app's clock says.
    public static readonly TimeSpan StartDelay = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan Every = TimeSpan.FromMinutes(3);

    protected override Task ExecuteAsync(CancellationToken stop) =>
        OpsLog.RunWorkerAsync(log, nameof(NotificationWorker), () => RunAsync(stop));

    private async Task RunAsync(CancellationToken stop)
    {
        try
        {
            await Task.Delay(StartDelay, stop);
            while (!stop.IsCancellationRequested)
            {
                try { await RunOnceAsync(stop); }
                catch (OperationCanceledException) when (stop.IsCancellationRequested) { break; }
                catch (Exception ex)
                {
                    log.LogWarning("The notification worker hit a problem ({Error}).", ex.GetType().Name);
                }
                await Task.Delay(Every, stop);
            }
        }
        catch (OperationCanceledException) { }
    }

    // One pass; returns how many emails it queued. A full queue leaves the rest for the next pass.
    public async Task<int> RunOnceAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var due = await NotificationRules.DueAsync(db, clock.GetUtcNow().UtcDateTime, null, null, ct);
        var queued = 0;
        foreach (var item in due)
        {
            if (!queue.Enqueue(new NotificationEmail(item.UserId, item.ProjectId))) break;
            queued++;
        }
        return queued;
    }
}

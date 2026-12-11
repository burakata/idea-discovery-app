using IdeaDiscovery.Api.Data;

namespace IdeaDiscovery.Api.Privacy;

// Runs once shortly after startup and then on a timer: an hourly consistent copy of
// the database, and a daily clean-up of personal details and old copies. A failure
// is logged and never stops the app. Logs say what happened, never what was in it.
public sealed class RetentionWorker(
    IServiceScopeFactory scopes, IConfiguration config, TimeProvider clock, ILogger<RetentionWorker> log) : BackgroundService
{
    public static readonly TimeSpan StartDelay = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan CopyEvery = TimeSpan.FromHours(1);
    public const int CopiesPerCleanUp = 24;

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        OpsLog.RunWorkerAsync(log, nameof(RetentionWorker), () => RunAsync(stoppingToken));

    private async Task RunAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(StartDelay, stoppingToken);
            using var timer = new PeriodicTimer(CopyEvery);
            var round = 0;
            do
            {
                MakeCopy();
                if (round++ % CopiesPerCleanUp == 0) await CleanUpAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) { }
    }

    private string? DatabaseFile() => Retention.DatabaseFile(config.GetConnectionString("Default") ?? "");

    private void MakeCopy()
    {
        try
        {
            var file = DatabaseFile();
            if (file is null)
            {
                log.LogInformation("The database is not a file, so no consistent copy was made.");
                return;
            }
            Retention.MakeConsistentCopy(file);
            log.LogInformation("Made a consistent copy of the database.");
        }
        catch (Exception ex)
        {
            log.LogWarning("The consistent copy of the database failed ({Error}).", ex.GetType().Name);
        }
    }

    private async Task CleanUpAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var blanked = await Retention.BlankOldPersonalDetailsAsync(db, now, ct);
            log.LogInformation("Blanked old sign-in and log details on {Count} rows.", blanked);
            if (!await Retention.CheckpointAsync(db, ct))
                log.LogWarning("The write-ahead log could not be emptied (the database was busy); the next daily run tries again.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning("Blanking old personal details failed ({Error}).", ex.GetType().Name);
        }
        try
        {
            var file = DatabaseFile();
            if (file is null) return;
            var deleted = Retention.DeleteOldCopies(Retention.BackupsFolderOf(file), now);
            log.LogInformation("Deleted {Count} old database copies.", deleted);
        }
        catch (Exception ex)
        {
            log.LogWarning("Deleting old database copies failed ({Error}).", ex.GetType().Name);
        }
    }
}

using System.Threading.Channels;

namespace IdeaDiscovery.Api.Lead;

// Wakes a background worker early. The database holds the work; this only saves the
// worker from waiting out its poll interval. One wake-up waits at most; more are dropped.
public sealed class WakeSignal
{
    private readonly Channel<bool> _wake = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    // Call after the work is committed.
    public void Wake() => _wake.Writer.TryWrite(true);

    // Waits for a wake-up or the poll interval (real time, whatever the app's clock says).
    public async Task WaitAsync(TimeSpan poll, CancellationToken stop)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
        timeout.CancelAfter(poll);
        try { await _wake.Reader.ReadAsync(timeout.Token); }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested) { }
    }
}

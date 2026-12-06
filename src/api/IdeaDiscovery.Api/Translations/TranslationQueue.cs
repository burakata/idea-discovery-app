using IdeaDiscovery.Api.Lead;

namespace IdeaDiscovery.Api.Translations;

// Wakes the translation worker once a message is stored or published. The database holds
// the work (a message with no translation row yet); this only saves it the poll wait.
public sealed class TranslationQueue
{
    private readonly WakeSignal _signal = new();

    // Call after the message is committed. Harmless when no worker runs.
    public void Wake() => _signal.Wake();

    public Task WaitAsync(TimeSpan poll, CancellationToken stop) => _signal.WaitAsync(poll, stop);
}

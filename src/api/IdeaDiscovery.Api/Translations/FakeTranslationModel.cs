namespace IdeaDiscovery.Api.Translations;

// A model for tests and Development: it records every request and answers from a queue
// the caller fills. With nothing queued it answers with the original text behind a
// "[target] " tag, which is obviously fake and never the same-language marker.
// Registered only when Ai:Provider is "Fake". It is not the Lead's fake.
public sealed class FakeTranslationModel : ITranslationModel
{
    private readonly object _lock = new();
    private readonly List<TranslationRequest> _calls = [];
    private readonly Queue<Func<TranslationRequest, CancellationToken, Task<string>>> _queued = new();

    // Every request received, oldest first (a snapshot).
    public IReadOnlyList<TranslationRequest> Calls
    {
        get { lock (_lock) return _calls.ToList(); }
    }

    // Queues the answer for the next call; queued answers are used once each, in order.
    public void Respond(Func<TranslationRequest, CancellationToken, Task<string>> next)
    {
        lock (_lock) _queued.Enqueue(next);
    }

    public void Respond(string answer) => Respond((_, _) => Task.FromResult(answer));

    public Task<string> TranslateAsync(TranslationRequest request, CancellationToken cancellationToken)
    {
        Func<TranslationRequest, CancellationToken, Task<string>>? next;
        lock (_lock)
        {
            _calls.Add(request);
            next = _queued.Count > 0 ? _queued.Dequeue() : null;
        }
        return next is null ? Task.FromResult($"[{request.Target}] {request.Text}") : next(request, cancellationToken);
    }
}

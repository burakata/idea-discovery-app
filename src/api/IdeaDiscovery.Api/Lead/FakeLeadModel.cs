namespace IdeaDiscovery.Api.Lead;

// A model for tests and Development: it records every request and answers from
// a queue the caller fills. Registered only when Ai:Provider is "Fake".
public sealed class FakeLeadModel : ILeadModel
{
    private const string DefaultAnswer = "Thank you. Could you tell me a little more about how this works today?";

    private readonly object _lock = new();
    private readonly List<LeadModelRequest> _calls = [];
    private readonly Queue<Func<LeadModelRequest, CancellationToken, Task<string>>> _queued = new();

    // Every request received, oldest first (a snapshot).
    public IReadOnlyList<LeadModelRequest> Calls
    {
        get { lock (_lock) return _calls.ToList(); }
    }

    // Queues the answer for the next call; queued answers are used once each, in order.
    public void Respond(Func<LeadModelRequest, CancellationToken, Task<string>> next)
    {
        lock (_lock) _queued.Enqueue(next);
    }

    public Task<string> DraftAsync(LeadModelRequest request, CancellationToken cancellationToken)
    {
        Func<LeadModelRequest, CancellationToken, Task<string>>? next;
        lock (_lock)
        {
            _calls.Add(request);
            next = _queued.Count > 0 ? _queued.Dequeue() : null;
        }
        return next is null ? Task.FromResult(DefaultAnswer) : next(request, cancellationToken);
    }
}

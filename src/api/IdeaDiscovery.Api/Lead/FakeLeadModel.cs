using System.Text.Json;
using System.Text.RegularExpressions;

namespace IdeaDiscovery.Api.Lead;

// A model for tests and Development: it records every request and answers from
// a queue the caller fills. Registered only when Ai:Provider is "Fake".
public sealed partial class FakeLeadModel : ILeadModel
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
        if (next is not null) return next(request, cancellationToken);
        return Task.FromResult(request.Kind == LeadRequestKind.SummaryProposals ? SummaryAnswer(request.Context) : DefaultAnswer);
    }

    // With nothing queued, a summary run gets one valid early statement that cites the newest
    // owner message, so the whole flow can be tried in Development.
    private static string SummaryAnswer(string context)
    {
        var owners = OwnerMessage().Matches(context);
        var proposals = owners.Count == 0
            ? Array.Empty<object>()
            : new object[]
            {
                new
                {
                    action = "add", group = "early",
                    text = new { en = "Example suggestion from the discussion.", tr = "Tartışmadan örnek bir öneri." },
                    messages = new[] { int.Parse(owners[^1].Groups[1].Value) },
                },
            };
        return JsonSerializer.Serialize(new { proposals });
    }

    [GeneratedRegex("""<message number="(\d+)" writer="[^"]*" role="owner" """)]
    private static partial Regex OwnerMessage();
}

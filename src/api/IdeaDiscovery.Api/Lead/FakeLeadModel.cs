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
        return Task.FromResult(request.Kind switch
        {
            LeadRequestKind.SummaryProposals => SummaryAnswer(request.Context),
            LeadRequestKind.ClarityReview => ReviewAnswer(request.Context),
            LeadRequestKind.DomainSpecialist => SpecialistAnswer(),
            LeadRequestKind.OutputDraft => DraftAnswer(request.Context),
            _ => DefaultAnswer,
        });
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

    // With nothing queued, a Clarity Reviewer run gets one valid review that cites the newest owner
    // message (or none, when no owner has written), so the flow can be tried in Development.
    private static string ReviewAnswer(string context)
    {
        var owners = OwnerMessage().Matches(context);
        var evidence = owners.Count == 0
            ? Array.Empty<object>()
            : [new { message = int.Parse(owners[^1].Groups[1].Value), point = "An owner said this in their own words." }];
        return JsonSerializer.Serialize(new
        {
            finding = "No intervention needed now.",
            evidence,
            ambiguity = (object?)null,
            interviewerIssue = (string?)null,
            nextAction = new { kind = "none", text = (string?)null, language = (string?)null, when = "later" },
            why = "The owners have not said anything that needs clarifying yet.",
            caution = (string?)null,
        });
    }

    private static string SpecialistAnswer() => JsonSerializer.Serialize(new
    {
        explanation = "This is an example answer from the development model. A general pattern is a way many similar businesses work.",
        question = "Is this close to what you mean, or is yours different?",
        language = Languages.Default,
    });

    // With nothing queued, a drafting run gets one valid draft of the output it was asked for.
    private static string DraftAnswer(string context)
    {
        var owners = OwnerMessage().Matches(context);
        var said = owners.Count == 0
            ? Array.Empty<object>()
            : [new { message = int.Parse(owners[^1].Groups[1].Value), point = "An owner said this in their own words." }];
        Dictionary<string, string> Example(string text) => Languages.All.ToDictionary(l => l, l => $"{text} ({l})");
        var answer = new Dictionary<string, object>
        {
            ["said"] = said,
            ["inferred"] = Array.Empty<string>(),
            ["open"] = new[] { "This is an example draft from the development model." },
        };
        if (context.Contains("<draft_task output=\"next-guide\"", StringComparison.Ordinal))
        {
            answer["topic"] = Example("Example topic");
            answer["questions"] = new[] { Example("Example question?") };
        }
        else if (context.Contains("<draft_task output=\"job-flow\"", StringComparison.Ordinal))
        {
            answer["steps"] = new[]
            {
                new { who = Example("Example person"), what = Example("Example step."), unknown = false, icon = "people" },
            };
        }
        else if (context.Contains("<draft_task output=\"similar-businesses\"", StringComparison.Ordinal))
        {
            answer["cards"] = new[] { new { label = Example("Example way"), how = Example("Example of how it works.") } };
        }
        else answer["text"] = Example("Example snapshot from the development model.");
        return JsonSerializer.Serialize(answer);
    }

    [GeneratedRegex("""<message number="(\d+)" writer="[^"]*" role="owner" """)]
    private static partial Regex OwnerMessage();
}

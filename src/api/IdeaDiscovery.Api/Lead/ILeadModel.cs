namespace IdeaDiscovery.Api.Lead;

// What the model is given for one draft. Context holds the project title and
// introduction and the conversation's messages, as text.
public sealed record LeadModelRequest(string SystemPrompt, string Context, string Language);

// The seam between the Lead's draft worker and whichever model answers.
public interface ILeadModel
{
    // The model's text. Throwing means the draft fails.
    Task<string> DraftAsync(LeadModelRequest request, CancellationToken cancellationToken);
}

namespace IdeaDiscovery.Api.Lead;

// What the model is asked for: a chat reply, suggestions for the shared summary, or a private
// specialist's answer for Burak. Real
// models read only the prompt and context; the kind lets the Development fake answer each in
// its own way without reading the prompt's words.
public enum LeadRequestKind { ChatDraft, SummaryProposals, ClarityReview, DomainSpecialist, SummaryEditor }

// What the model is given for one draft. Context holds the project title and
// introduction and the conversation's messages, as text.
public sealed record LeadModelRequest(
    string SystemPrompt, string Context, string Language, LeadRequestKind Kind = LeadRequestKind.ChatDraft);

// The seam between the Lead's draft worker and whichever model answers.
public interface ILeadModel
{
    // The model's text. Throwing means the draft fails.
    Task<string> DraftAsync(LeadModelRequest request, CancellationToken cancellationToken);
}

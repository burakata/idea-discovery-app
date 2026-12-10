using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Lead;

namespace IdeaDiscovery.Api.Specialists;

// The two specialists' system prompts, loaded once at startup from prompts/clarity-reviewer.md and
// prompts/domain-specialist.md (copied into the build output and the API image). Each run stores
// the Version of the one it used.
public sealed class SpecialistPrompts
{
    private readonly PromptFile _reviewer;
    private readonly PromptFile _domain;

    private SpecialistPrompts(PromptFile reviewer, PromptFile domain)
    {
        _reviewer = reviewer;
        _domain = domain;
    }

    public static SpecialistPrompts LoadFromBuildOutput() => Load(
        PromptFile.InBuildOutput("clarity-reviewer.md"), PromptFile.InBuildOutput("domain-specialist.md"));

    // Throws InvalidOperationException, saying what is wrong, when a file is missing or empty.
    public static SpecialistPrompts Load(string reviewerPath, string domainPath) => new(
        PromptFile.Load(reviewerPath, "The Clarity Reviewer's prompt", "clarity-reviewer.md"),
        PromptFile.Load(domainPath, "The Domain Specialist's prompt", "domain-specialist.md"));

    public string Text(AgentRole role) => For(role).Text;

    public string Version(AgentRole role) => For(role).Version;

    private PromptFile For(AgentRole role) => role == AgentRole.ClarityReviewer ? _reviewer : _domain;
}

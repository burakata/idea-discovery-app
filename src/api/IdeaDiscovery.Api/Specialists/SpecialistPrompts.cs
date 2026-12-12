using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Lead;

namespace IdeaDiscovery.Api.Specialists;

// The specialists' system prompts, loaded once at startup from prompts/clarity-reviewer.md,
// prompts/domain-specialist.md and prompts/summary-editor.md (copied into the build output and the
// API image). Each run stores the Version of the one it used.
public sealed class SpecialistPrompts
{
    private readonly PromptFile _reviewer;
    private readonly PromptFile _domain;
    private readonly PromptFile _editor;

    private SpecialistPrompts(PromptFile reviewer, PromptFile domain, PromptFile editor)
    {
        _reviewer = reviewer;
        _domain = domain;
        _editor = editor;
    }

    public static SpecialistPrompts LoadFromBuildOutput() => Load(
        PromptFile.InBuildOutput("clarity-reviewer.md"), PromptFile.InBuildOutput("domain-specialist.md"),
        PromptFile.InBuildOutput("summary-editor.md"));

    // Throws InvalidOperationException, saying what is wrong, when a file is missing or empty.
    public static SpecialistPrompts Load(string reviewerPath, string domainPath, string editorPath) => new(
        PromptFile.Load(reviewerPath, "The Clarity Reviewer's prompt", "clarity-reviewer.md"),
        PromptFile.Load(domainPath, "The Domain Specialist's prompt", "domain-specialist.md"),
        PromptFile.Load(editorPath, "The Summary Editor's prompt", "summary-editor.md"));

    public string Text(AgentRole role) => For(role).Text;

    public string Version(AgentRole role) => For(role).Version;

    private PromptFile For(AgentRole role) => role switch
    {
        AgentRole.ClarityReviewer => _reviewer,
        AgentRole.SummaryEditor => _editor,
        _ => _domain,
    };
}

using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Lead;

namespace IdeaDiscovery.Api.Specialists;

// The specialists' system prompts, loaded once at startup from prompts/clarity-reviewer.md,
// domain-specialist.md, summary-editor.md, visual-mapper.md and comparison.md (the Domain Specialist's
// comparison draft), all copied into the build output and the API image. Each run stores the Version
// of the one it used.
public sealed class SpecialistPrompts
{
    private readonly PromptFile _reviewer;
    private readonly PromptFile _domain;
    private readonly PromptFile _editor;
    private readonly PromptFile _mapper;
    private readonly PromptFile _comparison;

    private SpecialistPrompts(
        PromptFile reviewer, PromptFile domain, PromptFile editor, PromptFile mapper, PromptFile comparison)
    {
        _reviewer = reviewer;
        _domain = domain;
        _editor = editor;
        _mapper = mapper;
        _comparison = comparison;
    }

    public static SpecialistPrompts LoadFromBuildOutput() => Load(
        PromptFile.InBuildOutput("clarity-reviewer.md"), PromptFile.InBuildOutput("domain-specialist.md"),
        PromptFile.InBuildOutput("summary-editor.md"), PromptFile.InBuildOutput("visual-mapper.md"),
        PromptFile.InBuildOutput("comparison.md"));

    // Throws InvalidOperationException, saying what is wrong, when a file is missing or empty.
    public static SpecialistPrompts Load(
        string reviewerPath, string domainPath, string editorPath, string mapperPath, string comparisonPath) => new(
        PromptFile.Load(reviewerPath, "The Clarity Reviewer's prompt", "clarity-reviewer.md"),
        PromptFile.Load(domainPath, "The Domain Specialist's prompt", "domain-specialist.md"),
        PromptFile.Load(editorPath, "The Summary Editor's prompt", "summary-editor.md"),
        PromptFile.Load(mapperPath, "The Visual Mapper's prompt", "visual-mapper.md"),
        PromptFile.Load(comparisonPath, "The comparison prompt", "comparison.md"));

    public string Text(AgentRole role, DraftTask? task) => For(role, task).Text;

    public string Version(AgentRole role, DraftTask? task) => For(role, task).Version;

    private PromptFile For(AgentRole role, DraftTask? task) => role switch
    {
        AgentRole.ClarityReviewer => _reviewer,
        AgentRole.SummaryEditor => _editor,
        AgentRole.VisualMapper => _mapper,
        _ => task is null ? _domain : _comparison,
    };
}

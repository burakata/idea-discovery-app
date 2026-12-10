using IdeaDiscovery.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace IdeaDiscovery.Api.Projects;

// Burak's instructions for the AI on one project: the one place that finds the current version
// (the highest Number), for his project read and for every AI context.
public static class ProjectInstructions
{
    // The project's current version, or null when it never had any. An empty version
    // (instructions removed) is returned as it is; callers that feed the AI check HasText.
    public static Task<ProjectInstructionVersion?> CurrentAsync(
        AppDbContext db, Guid projectId, CancellationToken ct = default) =>
        db.ProjectInstructionVersions.AsNoTracking()
            .Where(v => v.ProjectId == projectId).OrderByDescending(v => v.Number).FirstOrDefaultAsync(ct);
}

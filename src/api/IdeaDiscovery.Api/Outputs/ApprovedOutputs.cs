using System.Text;
using IdeaDiscovery.Api.Data;
using Microsoft.EntityFrameworkCore;
using static IdeaDiscovery.Api.Lead.LeadContext;

namespace IdeaDiscovery.Api.Outputs;

// The reads of approved output versions, every one scoped to its project: what the members'
// reads show, and the block the models are given.
public static class ApprovedOutputs
{
    // The project's latest Approved version of one kind, or null.
    public static Task<OutputVersion?> LatestAsync(
        AppDbContext db, Guid projectId, OutputKind kind, CancellationToken ct = default) =>
        Approved(db, projectId, kind).OrderByDescending(v => v.Number).FirstOrDefaultAsync(ct);

    private static IQueryable<OutputVersion> Approved(AppDbContext db, Guid projectId, OutputKind kind) =>
        db.OutputVersions.AsNoTracking()
            .Where(v => v.ProjectId == projectId && v.Kind == kind && v.State == OutputState.Approved);

    // The number of the latest Approved version of one output (of one conversation, for the next
    // guide), or 0.
    public static async Task<int> LatestNumberAsync(
        AppDbContext db, Guid projectId, OutputKind kind, int? conversation, CancellationToken ct = default) =>
        await Approved(db, projectId, kind).Where(v => conversation == null || v.ConversationNumber == conversation)
            .MaxAsync(v => (int?)v.Number, ct) ?? 0;

    // The number a new version takes: after every version of the kind, drafts and rejected included.
    public static async Task<int> NextNumberAsync(
        AppDbContext db, Guid projectId, OutputKind kind, CancellationToken ct = default) =>
        (await db.OutputVersions.Where(v => v.ProjectId == projectId && v.Kind == kind)
            .MaxAsync(v => (int?)v.Number, ct) ?? 0) + 1;

    // The latest snapshot, unless there is none or it was removed.
    public static async Task<OutputContent.Snapshot?> SnapshotAsync(
        AppDbContext db, Guid projectId, CancellationToken ct = default)
    {
        var version = await LatestAsync(db, projectId, OutputKind.IdeaSnapshot, ct);
        if (version is null) return null;
        var snapshot = OutputContent.Read<OutputContent.Snapshot>(version.ContentJson);
        return snapshot.IsEmpty ? null : snapshot;
    }

    // The guide of each conversation number that has one: the latest saved for it, unless that one
    // removed it. The questions are Burak's: only the topic may reach owners.
    public static async Task<Dictionary<int, OutputContent.Guide>> GuidesAsync(
        AppDbContext db, Guid projectId, CancellationToken ct = default)
    {
        var versions = await Approved(db, projectId, OutputKind.NextGuide).OrderBy(v => v.Number).ToListAsync(ct);
        var latest = new Dictionary<int, OutputContent.Guide>();
        foreach (var version in versions)
        {
            if (version.ConversationNumber is { } number)
                latest[number] = OutputContent.Read<OutputContent.Guide>(version.ContentJson);
        }
        return latest.Where(g => !g.Value.IsEmpty).ToDictionary(g => g.Key, g => g.Value);
    }

    // The <approved_outputs> block of what a model is told about the project: the snapshot, the job
    // flow and the guide of the conversation being read, all escaped. Empty when there is none.
    public static async Task<string> BlockAsync(
        AppDbContext db, Guid projectId, int conversationNumber, CancellationToken ct, bool includeQuestions = true)
    {
        var snapshot = await SnapshotAsync(db, projectId, ct);
        var flow = await LatestAsync(db, projectId, OutputKind.JobFlow, ct);
        var steps = flow is null ? [] : OutputContent.Read<OutputContent.JobFlowOut>(flow.ContentJson).Steps;
        var guide = (await GuidesAsync(db, projectId, ct)).GetValueOrDefault(conversationNumber);
        if (snapshot is null && steps.Count == 0 && guide is null) return "";

        var text = new StringBuilder();
        void Line(string label, string? value) => text.AppendLine($"{label}: {EscapeText(value ?? "")}");

        text.AppendLine("<approved_outputs>");
        foreach (var code in Languages.All)
        {
            if (snapshot is not null) Line($"Snapshot ({code})", snapshot.Text.GetValueOrDefault(code));
            for (var i = 0; i < steps.Count; i++)
            {
                var unknown = steps[i].Unknown ? ", not known yet" : "";
                Line($"Job flow step {i + 1} ({code}{unknown})",
                    $"{steps[i].Who.GetValueOrDefault(code)}: {steps[i].What.GetValueOrDefault(code)}");
            }
            if (guide is null) continue;
            Line($"Topic for this discussion ({code})", guide.Topic.GetValueOrDefault(code));
            if (!includeQuestions) continue;
            for (var i = 0; i < guide.Questions.Count; i++)
                Line($"Question {i + 1} to ask ({code})", guide.Questions[i].GetValueOrDefault(code));
        }
        text.AppendLine("</approved_outputs>");
        return text.ToString();
    }
}

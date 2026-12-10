using System.Text.Json;
using IdeaDiscovery.Api.Auth;
using IdeaDiscovery.Api.Data;
using IdeaDiscovery.Api.Projects;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static IdeaDiscovery.Api.Data.SqliteRetry;

namespace IdeaDiscovery.Api.Outputs;

// What the idea page shows owners: Burak types the job flow and the similar businesses, each save
// is a new Approved version, and members read the latest Approved version of each. Every route
// asks ProjectAccess for the project first and scopes every query to its id.
public static class OutputEndpoints
{
    public static void MapOutputs(this IEndpointRouteBuilder app)
    {
        // Members and Burak. Nothing but the latest approved content: no numbers, authors or drafts.
        app.MapGet("/projects/{projectId:guid}/idea", async (Guid projectId, HttpContext http, AppDbContext db) =>
        {
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            var jobFlow = await Latest(db, project.Id, OutputKind.JobFlow);
            var similar = await Latest(db, project.Id, OutputKind.SimilarBusinesses);
            return Results.Ok(new { jobFlow = Content(jobFlow), similarBusinesses = Content(similar) });
        });

        var consultant = app.MapGroup("/consultant").RequireAuthorization(SessionValidation.ConsultantPolicy);

        consultant.MapGet("/projects/{projectId:guid}/outputs/{kind}", async (
            Guid projectId, string kind, HttpContext http, AppDbContext db) =>
        {
            if (OutputContent.KindOf(kind) is not { } outputKind) return Results.NotFound();
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            return Results.Ok(View(await Latest(db, project.Id, outputKind)));
        });

        consultant.MapPut("/projects/{projectId:guid}/outputs/{kind}", async (
            Guid projectId, string kind, HttpContext http, AppDbContext db, TimeProvider clock) =>
        {
            if (OutputContent.KindOf(kind) is not { } outputKind) return Results.NotFound();
            var project = await ProjectAccess.FindAsync(db, http.User, projectId);
            if (project is null) return Results.NotFound();
            var body = await ReadBody(http);
            var content = body is { } element ? OutputContent.Normalise(outputKind, element) : null;
            if (content is null) return Results.BadRequest(new { error = "invalid_request" });

            var actor = SessionValidation.UserId(http.User)!.Value;
            try
            {
                return await Retrying(async () =>
                {
                    db.ChangeTracker.Clear(); // a retry must not add the rows twice
                    var current = await Latest(db, project.Id, outputKind);
                    if (current?.ContentJson == content) return Results.Ok(View(current));
                    var now = clock.GetUtcNow().UtcDateTime;
                    var version = new OutputVersion
                    {
                        Id = Guid.NewGuid(), ProjectId = project.Id, Kind = outputKind,
                        Number = (current?.Number ?? 0) + 1, ContentJson = content, State = OutputState.Approved,
                        CreatedById = actor, CreatedAt = now, DecidedById = actor, DecidedAt = now,
                    };
                    db.OutputVersions.Add(version);
                    // Never the text: only which output and which version.
                    AuditLog.Add(db, clock, "output_saved", actor, http.Connection.RemoteIpAddress?.ToString(),
                        project.Id, $"kind:{OutputContent.Slug(outputKind)} version:{version.Number}");
                    await db.SaveChangesAsync();
                    return Results.Ok(View(version));
                });
            }
            catch (DbUpdateException ex) when (IsUniqueViolation(ex))
            {
                return Results.Conflict(new { error = "output_changed" });
            }
        }).WithMetadata(new RequestSizeLimitAttribute(OutputBodyBytes));
    }

    private const long OutputBodyBytes = 64 * 1024;

    // The project's latest Approved version of one kind, or null.
    private static Task<OutputVersion?> Latest(AppDbContext db, Guid projectId, OutputKind kind) =>
        db.OutputVersions.AsNoTracking()
            .Where(v => v.ProjectId == projectId && v.Kind == kind && v.State == OutputState.Approved)
            .OrderByDescending(v => v.Number).FirstOrDefaultAsync();

    private static JsonElement? Content(OutputVersion? version) =>
        version is null ? null : JsonSerializer.Deserialize<JsonElement>(version.ContentJson);

    private static object View(OutputVersion? version) => new
    {
        current = version is null ? null : new { number = version.Number, content = Content(version), createdAt = version.CreatedAt },
    };

    private static async Task<JsonElement?> ReadBody(HttpContext http)
    {
        try { return http.Request.HasJsonContentType() ? await http.Request.ReadFromJsonAsync<JsonElement>() : null; }
        catch (JsonException) { return null; }
        catch (BadHttpRequestException) { return null; }
    }
}

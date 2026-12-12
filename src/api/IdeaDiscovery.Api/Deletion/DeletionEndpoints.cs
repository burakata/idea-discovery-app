using IdeaDiscovery.Api.Auth;
using IdeaDiscovery.Api.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static IdeaDiscovery.Api.Data.SqliteRetry;

namespace IdeaDiscovery.Api.Deletion;

// Burak deletes a person's account, or a project with everything in it (PRD Milestone 4). Both ask
// for the typed name. The statements are DeletionScripts', in one transaction with the log entry the
// restore replay reads; then the file is rewritten, so deleted rows are not left readable in it.
public static class DeletionEndpoints
{
    private sealed record DeletePerson(string? ConfirmName, bool WithMessages);

    private sealed record DeleteProject(string? ConfirmName);

    public static void MapDeletion(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/consultant").RequireAuthorization(SessionValidation.ConsultantPolicy);

        group.MapPost("/people/{userId:guid}/delete", async (
            Guid userId, DeletePerson body, HttpContext http, AppDbContext db, DeletionScripts scripts,
            TimeProvider clock, ILoggerFactory logs) =>
        {
            var person = await db.Users.AsNoTracking().Where(u => u.Id == userId)
                .Select(u => new { u.DisplayName, u.IsConsultant }).SingleOrDefaultAsync();
            if (person is null) return Results.NotFound();
            if (person.IsConsultant) return Results.Conflict(new { error = "cannot_delete_consultant" });
            if (!Matches(body.ConfirmName, person.DisplayName)) return Results.BadRequest(new { error = "name_mismatch" });

            var messages = body.WithMessages ? "deleted" : "kept";
            return await RunAsync(db, logs, new Deletion(
                $"""
                CREATE TEMP TABLE target (Id TEXT, WithMessages INTEGER);
                INSERT INTO target SELECT Id, {(body.WithMessages ? 1 : 0)} FROM Users WHERE Id = $id COLLATE NOCASE AND IsConsultant = 0;
                """,
                "target", scripts.Person, "person_deleted_by_hand",
                $"'user:' || lower(Id) || ' messages:{messages}'", userId, Actor(http), Ip(http), clock.GetUtcNow().UtcDateTime));
        });

        group.MapPost("/projects/{projectId:guid}/delete", async (
            Guid projectId, DeleteProject body, HttpContext http, AppDbContext db, DeletionScripts scripts,
            TimeProvider clock, ILoggerFactory logs) =>
        {
            var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(p => p.Id == projectId);
            if (project is null) return Results.NotFound();
            if (!Languages.All.Any(language => Matches(body.ConfirmName, project.Title(language))))
                return Results.BadRequest(new { error = "name_mismatch" });

            return await RunAsync(db, logs, new Deletion(
                """
                CREATE TEMP TABLE doomed_project (Id TEXT);
                INSERT INTO doomed_project SELECT Id FROM Projects WHERE Id = $id COLLATE NOCASE;
                """,
                "doomed_project", scripts.Project, "project_deleted",
                "'project:' || lower(Id)", projectId, Actor(http), Ip(http), clock.GetUtcNow().UtcDateTime));
        });
    }

    // What was typed must be the name as shown; an empty name never matches.
    private static bool Matches(string? typed, string name) =>
        !string.IsNullOrWhiteSpace(typed) && string.Equals(typed.Trim(), name.Trim(), StringComparison.Ordinal);

    // Select fills the temp table Target; Details is the SQL that makes the log entry's text from its rows.
    private sealed record Deletion(
        string Select, string Target, string Statements, string Action, string Details,
        Guid Id, Guid? Actor, string? Ip, DateTime At);

    // A connection of its own, not pooled: the scripts make temp tables, which go when it closes.
    private static async Task<IResult> RunAsync(AppDbContext db, ILoggerFactory logs, Deletion deletion)
    {
        var log = logs.CreateLogger("Deletion");
        var connectionString = new SqliteConnectionStringBuilder(db.Database.GetConnectionString())
        {
            Pooling = false,
            ForeignKeys = true,
        }.ToString();

        await using var connection = await Retrying(async () =>
        {
            var open = new SqliteConnection(connectionString);
            try
            {
                await open.OpenAsync();
                await DeleteAsync(open, deletion);
                return open;
            }
            catch
            {
                // Closing rolls the transaction back.
                await open.DisposeAsync();
                throw;
            }
        });
        // Nothing was selected: someone else deleted it first.
        if (await ScalarAsync(connection, $"SELECT COUNT(*) FROM {deletion.Target}") == 0) return Results.NotFound();

        log.LogInformation("{Action}: {Id}.", deletion.Action, deletion.Id);
        return Results.Ok(new { fileRewritten = await RewriteFileAsync(connection, log) });
    }

    private static async Task DeleteAsync(SqliteConnection connection, Deletion deletion)
    {
        await using var tx = connection.BeginTransaction();
        await using (var command = connection.CreateCommand())
        {
            command.Transaction = tx;
            command.CommandText = $"""
                {deletion.Select}
                {deletion.Statements}
                INSERT INTO AuditEvents (Id, Action, ActorUserId, ProjectId, Details, IpAddress, CreatedAt)
                  SELECT $event, '{deletion.Action}', $actor, NULL, {deletion.Details}, $ip, $at FROM {deletion.Target};
                """;
            command.Parameters.AddWithValue("$id", deletion.Id.ToString());
            command.Parameters.AddWithValue("$event", Guid.NewGuid());
            command.Parameters.AddWithValue("$actor", (object?)deletion.Actor ?? DBNull.Value);
            command.Parameters.AddWithValue("$ip", (object?)deletion.Ip ?? DBNull.Value);
            command.Parameters.AddWithValue("$at", deletion.At);
            await command.ExecuteNonQueryAsync();
        }
        // A broken reference would mean the statements missed a table: nothing is committed.
        if (await ScalarAsync(connection, "SELECT COUNT(*) FROM pragma_foreign_key_check", tx) != 0)
            throw new InvalidOperationException($"{deletion.Action} would leave a broken reference.");
        await tx.CommitAsync();
    }

    // False when SQLite could not: the deletion stands, and old values may stay in free pages or the log.
    private static async Task<bool> RewriteFileAsync(SqliteConnection connection, ILogger log)
    {
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA busy_timeout = 5000; VACUUM;";
            await command.ExecuteNonQueryAsync();
            // The first column is 1 when readers or writers kept the log from being emptied.
            if (await ScalarAsync(connection, "PRAGMA wal_checkpoint(TRUNCATE)") == 0) return true;
            log.LogWarning("The deletion is committed, but the write-ahead log could not be emptied (busy).");
        }
        catch (SqliteException ex)
        {
            log.LogWarning("The deletion is committed, but the database file could not be rewritten (SQLite error {Code}).", ex.SqliteErrorCode);
        }
        return false;
    }

    private static async Task<long> ScalarAsync(SqliteConnection connection, string sql, SqliteTransaction? tx = null)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = tx;
        command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    private static Guid? Actor(HttpContext http) => SessionValidation.UserId(http.User);

    private static string? Ip(HttpContext http) => http.Connection.RemoteIpAddress?.ToString();
}

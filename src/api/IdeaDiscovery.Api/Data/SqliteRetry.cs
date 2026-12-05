using Microsoft.Data.Sqlite;

namespace IdeaDiscovery.Api.Data;

// Helpers for SQLite's busy and unique-violation errors, shared by the endpoints
// and the Lead's worker.
public static class SqliteRetry
{
    // SQLite reports a busy or locked database at once under shared access; a
    // short retry lets the other writer finish.
    public static async Task<T> Retrying<T>(Func<Task<T>> work)
    {
        for (var attempt = 0; ; attempt++)
        {
            try { return await work(); }
            catch (Exception ex) when (attempt < 8 && Sqlite(ex) is { SqliteErrorCode: 5 or 6 })
            {
                await Task.Delay(25 * (attempt + 1));
            }
        }
    }

    public static bool IsUniqueViolation(Exception ex) => Sqlite(ex) is { SqliteErrorCode: 19 };

    private static SqliteException? Sqlite(Exception ex) => ex as SqliteException ?? ex.InnerException as SqliteException;
}

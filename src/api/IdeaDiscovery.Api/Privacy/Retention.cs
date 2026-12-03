using IdeaDiscovery.Api.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace IdeaDiscovery.Api.Privacy;

// What the app forgets and what it copies, as plain code the worker calls and the
// tests can run. It changes only the fields and files named here.
public static class Retention
{
    // Sign-in device and address, audit addresses and join-request device and address
    // are blanked this long after the row was recorded. A fixed rule, not a setting.
    public static readonly TimeSpan PersonalDetailsKept = TimeSpan.FromDays(30);

    // Copies made before an update and replaced databases (update.sh, rollback.sh).
    public static readonly TimeSpan OldCopiesKept = TimeSpan.FromDays(30);

    public const string BackupsFolderName = "backups";
    public const string ConsistentCopyName = "latest-consistent.db";
    private static readonly string[] OldCopyPatterns = ["pre-update-*.db", "rolled-back-*.db"];

    // Blanks only Device and IpAddress, and only on rows recorded before the cutoff.
    public static async Task<int> BlankOldPersonalDetailsAsync(AppDbContext db, DateTime now, CancellationToken ct = default)
    {
        var cutoff = now - PersonalDetailsKept;
        var count = await db.UserSessions
            .Where(s => s.CreatedAt < cutoff && (s.Device != null || s.IpAddress != null))
            .ExecuteUpdateAsync(u => u
                .SetProperty(s => s.Device, (string?)null)
                .SetProperty(s => s.IpAddress, (string?)null), ct);
        count += await db.AuditEvents
            .Where(a => a.CreatedAt < cutoff && a.IpAddress != null)
            .ExecuteUpdateAsync(u => u.SetProperty(a => a.IpAddress, (string?)null), ct);
        count += await db.JoinRequests
            .Where(r => r.CreatedAt < cutoff && (r.Device != null || r.IpAddress != null))
            .ExecuteUpdateAsync(u => u
                .SetProperty(r => r.Device, (string?)null)
                .SetProperty(r => r.IpAddress, (string?)null), ct);
        return count;
    }

    // Deletes pre-update-*.db and rolled-back-*.db (and the -wal file saved beside
    // each) last written before the cutoff. Nothing else in the folder is touched.
    public static int DeleteOldCopies(string backupsFolder, DateTime now)
    {
        if (!Directory.Exists(backupsFolder)) return 0;
        var cutoff = now - OldCopiesKept;
        var deleted = 0;
        foreach (var pattern in OldCopyPatterns)
        {
            foreach (var file in Directory.EnumerateFiles(backupsFolder, pattern).ToList())
            {
                if (File.GetLastWriteTimeUtc(file) >= cutoff) continue;
                File.Delete(file);
                if (File.Exists(file + "-wal")) File.Delete(file + "-wal");
                deleted++;
            }
        }
        return deleted;
    }

    // The database as a file, or null when it is not one (in memory, as in tests, or
    // not created yet).
    public static string? DatabaseFile(string connectionString)
    {
        var builder = new SqliteConnectionStringBuilder(connectionString);
        var source = builder.DataSource;
        if (string.IsNullOrWhiteSpace(source) || builder.Mode == SqliteOpenMode.Memory
            || source.Equals(":memory:", StringComparison.Ordinal)
            || source.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            return null;
        var full = Path.GetFullPath(source);
        return File.Exists(full) ? full : null;
    }

    public static string BackupsFolderOf(string databaseFile) =>
        Path.Combine(Path.GetDirectoryName(databaseFile)!, BackupsFolderName);

    // A consistent copy of the running database: SQLite writes it as one transaction
    // (VACUUM INTO) to a temporary file, which then replaces the previous copy in one
    // step. A reader never sees half a copy. Returns the copy's path.
    public static string MakeConsistentCopy(string databaseFile)
    {
        var folder = BackupsFolderOf(databaseFile);
        Directory.CreateDirectory(folder);
        var temporary = Path.Combine(folder, ConsistentCopyName + ".tmp");
        var target = Path.Combine(folder, ConsistentCopyName);
        File.Delete(temporary);
        try
        {
            var connection = new SqliteConnectionStringBuilder
            {
                DataSource = databaseFile,
                Mode = SqliteOpenMode.ReadWrite,
                Pooling = false,
            }.ToString();
            using (var db = new SqliteConnection(connection))
            {
                db.Open();
                using var command = db.CreateCommand();
                command.CommandText = "VACUUM INTO $path";
                command.Parameters.AddWithValue("$path", temporary);
                command.ExecuteNonQuery();
            }
            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
        return target;
    }
}

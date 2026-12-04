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

    // The copy docs/deployment.md has Burak take before deleting someone's data by hand.
    // It still holds what was deleted, so it goes sooner.
    public static readonly TimeSpan BeforeDeletionCopiesKept = TimeSpan.FromDays(7);

    public const string BackupsFolderName = "backups";
    public const string ConsistentCopyName = "latest-consistent.db";

    // Each name pattern and how long a file with it may live. The copy of a file
    // saved beside it as "<name>-wal" goes with it.
    private static readonly (string Pattern, TimeSpan Kept)[] OldCopyRules =
    [
        ("pre-update-*.db", OldCopiesKept),
        ("rolled-back-*.db", OldCopiesKept),
        ("before-deletion-*.db", BeforeDeletionCopiesKept),
    ];

    // Blanks only Device and IpAddress, and only on rows recorded before the cutoff.
    // secure_delete makes SQLite overwrite the old values with zeros in the database
    // file, instead of leaving them in the page until something else reuses it. It is
    // simpler and safer than VACUUM, which rewrites the whole file and needs room for a
    // second copy while the app is running. The setting belongs to one connection, so
    // this holds one open and puts the previous value back. The old values can also
    // still sit in the write-ahead log: call CheckpointAsync afterwards.
    public static async Task<int> BlankOldPersonalDetailsAsync(AppDbContext db, DateTime now, CancellationToken ct = default)
    {
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            var previous = Convert.ToInt64(await ScalarAsync(db, "PRAGMA secure_delete", ct));
            await db.Database.ExecuteSqlRawAsync("PRAGMA secure_delete = ON", ct);
            try
            {
                return await BlankAsync(db, now, ct);
            }
            finally
            {
                await db.Database.ExecuteSqlRawAsync("PRAGMA secure_delete = " + Math.Clamp(previous, 0, 2), CancellationToken.None);
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    // Moves what the write-ahead log holds into the database file and empties the log,
    // so blanked values are not kept in it. Returns false when readers kept it from
    // finishing (the next daily run tries again).
    public static async Task<bool> CheckpointAsync(AppDbContext db, CancellationToken ct = default)
    {
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            // The first column is 1 when the checkpoint could not finish.
            return Convert.ToInt64(await ScalarAsync(db, "PRAGMA wal_checkpoint(TRUNCATE)", ct)) == 0;
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private static async Task<object?> ScalarAsync(AppDbContext db, string sql, CancellationToken ct)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteScalarAsync(ct);
    }

    private static async Task<int> BlankAsync(AppDbContext db, DateTime now, CancellationToken ct)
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

    // Deletes pre-update-*.db, rolled-back-*.db and before-deletion-*.db (and the -wal
    // file saved beside each) last written longer ago than that kind may be kept.
    // Nothing else in the folder is touched.
    public static int DeleteOldCopies(string backupsFolder, DateTime now)
    {
        if (!Directory.Exists(backupsFolder)) return 0;
        var deleted = 0;
        foreach (var (pattern, kept) in OldCopyRules)
        {
            var cutoff = now - kept;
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

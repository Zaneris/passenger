using System.Data.Common;
using DuckDB.NET.Data;
using Microsoft.Data.Sqlite;
using MySqlConnector;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>What a database Passenger runs in its own process (SQLite's, DuckDB's) reaches beyond its own file: the open
/// folder once it is trusted, and nothing else, whoever's connection it is. Each connection is held so as it opens:
/// DuckDB's files outside the folder, the network, extensions, secrets kept on disk and spilled data refused and its
/// configuration locked; SQLite's extensions off, its file's views and triggers held to SQL's innocuous functions, and
/// every database it attaches or vacuums into inside the folder.</summary>
internal static class DatabaseReach
{
    /// <summary>The settings a DuckDB connection's string may give at its start, none reaching a file, the network or an
    /// extension; any other refused, as the lock holds the rest itself.</summary>
    private static readonly HashSet<string> DuckDbKept = new(StringComparer.OrdinalIgnoreCase)
    {
        "Data Source", "DataSource", "access_mode", "threads", "worker_threads", "memory_limit", "max_memory", "default_order", "default_null_order",
        "preserve_insertion_order", "timezone", "calendar", "default_collation", "checkpoint_threshold", "wal_autocheckpoint",
    };

    /// <summary>The pragmas whose value is where SQLite writes its files, or whether a file's schema runs any function:
    /// none set on a held connection.</summary>
    private static readonly HashSet<string> SqliteHeld = new(StringComparer.OrdinalIgnoreCase) { "temp_store_directory", "data_store_directory", "trusted_schema" };

    /// <summary>The folder a connection of <paramref name="source"/> reaches, canonical; null where it reaches none: no
    /// folder, or one not trusted yet.</summary>
    internal static string? Of(DatabaseSource source) =>
        source.Folder is { Length: > 0 } folder && Directory.Exists(folder) && WorkspaceTrust.Trusts(folder) ? PathNames.Canonical(folder) : null;

    /// <summary>A DuckDB connection's string checked before it opens: a setting it gives that the lock does not keep refused,
    /// naming it.</summary>
    internal static void CheckDuckDbSettings(string connection)
    {
        DbConnectionStringBuilder given = new() { ConnectionString = connection };
        if (given.Keys.Cast<string>().FirstOrDefault(key => !DuckDbKept.Contains(key)) is { } refused)
        {
            throw new DatabaseClientException(Refusals.DuckDbSettingRefused(refused));
        }
    }

    /// <summary>Holds a connection just opened of an in-process database to what <paramref name="source"/> reaches; any other
    /// is left as it is.</summary>
    internal static async Task HoldAsync(DbConnection connection, DatabaseSource source, CancellationToken cancel)
    {
        switch (connection)
        {
            case DuckDBConnection duck:
                await HoldAsync(duck, Of(source), DatabaseKind.DuckDb.Engine.FileOf(duck.ConnectionString), cancel);
                break;
            case SqliteConnection sqlite:
                await HoldAsync(sqlite, Of(source), cancel);
                break;
        }
    }

    /// <summary>A DuckDB database's lock, its settings made once for the database (a file's connections share one) and read
    /// back whoever made them: refused where another window's connection holds it reaching a folder this one does not.</summary>
    private static async Task HoldAsync(DuckDBConnection connection, string? reach, string file, CancellationToken cancel)
    {
        string? allowed = reach is null ? null : reach.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (await HeldAsync(connection, allowed, file, cancel) is null)
        {
            try
            {
                // Each before external access goes, which no setting brings back, and the lock last.
                await SetAsync(connection, "SET temp_directory = ''", cancel);
                if (allowed is not null)
                {
                    await SetAsync(connection, $"SET allowed_directories = ['{allowed.Replace("'", "''", StringComparison.Ordinal)}']", cancel);
                }
                await SetAsync(connection, "SET enable_external_access = false", cancel);
                await SetAsync(connection, "SET autoinstall_known_extensions = false", cancel);
                await SetAsync(connection, "SET autoload_known_extensions = false", cancel);
                await SetAsync(connection, "SET allow_persistent_secrets = false", cancel);
                await SetAsync(connection, "SET lock_configuration = true", cancel);
            }
            catch (DbException raced)
            {
                IdeLog.Write(IdeLog.Ide, $"Database: DuckDB's lock was made by another connection of its database first: {raced.Message}");
            }
        }
        if (await HeldAsync(connection, allowed, file, cancel) is not true)
        {
            throw new DatabaseClientException(Refusals.DuckDbHeldWider(file.Length > 0 ? Path.GetFileName(file) : DatabaseWords.DuckDbInMemory.English));
        }
    }

    /// <summary>Whether DuckDB's database is held: true where locked reaching no more than <paramref name="allowed"/> and its
    /// own <paramref name="file"/> (and its write-ahead log's files, which DuckDB allows itself), false where locked otherwise,
    /// null where not locked yet.</summary>
    private static async Task<bool?> HeldAsync(DuckDBConnection connection, string? allowed, string file, CancellationToken cancel)
    {
        DatabaseRows state = await DatabaseClient.ReadAsync(connection, "SELECT current_setting('lock_configuration')::BOOLEAN, current_setting('enable_external_access')::BOOLEAN, "
            + "current_setting('autoinstall_known_extensions')::BOOLEAN, current_setting('autoload_known_extensions')::BOOLEAN, current_setting('allow_persistent_secrets')::BOOLEAN, "
            + "current_setting('temp_directory')::VARCHAR", [], cancel);
        if (state.Rows is not [var settings] || settings[0] is not true)
        {
            return null;
        }
        DatabaseRows directories = await DatabaseClient.ReadAsync(connection, "SELECT unnest(current_setting('allowed_directories')::VARCHAR[])", [], cancel);
        DatabaseRows paths = await DatabaseClient.ReadAsync(connection, "SELECT unnest(current_setting('allowed_paths')::VARCHAR[])", [], cancel);
        string[] own = file.Length == 0 ? [] : [.. new[] { "", ".wal", ".wal.checkpoint", ".wal.recovery" }.Select(end => Slashed(Path.GetFullPath(file)) + end)];
        bool within = directories.Rows.All(row => allowed is not null && row[0] is string directory && PathNames.Same(Slashed(directory), Slashed(allowed)))
            && paths.Rows.All(row => row[0] is string path && (own.Any(mine => PathNames.Same(Slashed(path), mine)) || allowed is not null && PathNames.IsUnder(Slashed(path), Slashed(allowed))));
        return within && settings is [_, false, false, false, false, ""];
    }

    /// <summary>A path as DuckDB writes an allowed one, with forward slashes, and none at its end.</summary>
    private static string Slashed(string path) => path.Replace('\\', '/').TrimEnd('/');

    private static async Task SetAsync(DbConnection connection, string statement, CancellationToken cancel)
    {
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = statement;
        await command.ExecuteNonQueryAsync(cancel);
    }

    /// <summary>Has nothing in this process take the engine's lock off a file until the connection that has it open is disposed (<see cref="HeldFiles"/>).</summary>
    internal static void Keep(DbConnection connection, string file)
    {
        IDisposable held = HeldFiles.Hold(file);
        connection.Disposed += (_, _) => held.Dispose();
    }

    /// <summary>A SQLite connection's hold: no extension loaded, a file's schema running only SQL's innocuous functions, and
    /// its authorizer refusing a database attached (VACUUM INTO's too) outside <paramref name="reach"/>, and a pragma
    /// moving where it writes or what its schema runs.</summary>
    private static async Task HoldAsync(SqliteConnection connection, string? reach, CancellationToken cancel)
    {
        connection.EnableExtensions(false);
        await SetAsync(connection, "PRAGMA trusted_schema = OFF", cancel);
        // An open connection always has its handle.
        int set = SQLitePCL.raw.sqlite3_set_authorizer(connection.Handle!, (_, action, first, second, _, _) =>
        {
            string? named = first.utf8_to_string();
            int answer = Authorized(action, named, second.utf8_to_string(), reach);
            if (answer == SQLitePCL.raw.SQLITE_OK && action == SQLitePCL.raw.SQLITE_ATTACH && named is not (null or "" or ":memory:"))
            {
                Keep(connection, Path.GetFullPath(named));
            }
            return answer;
        }, null!);
        if (set != SQLitePCL.raw.SQLITE_OK)
        {
            throw new DatabaseClientException(Words.Verbatim(SQLitePCL.raw.sqlite3_errstr(set).utf8_to_string()));
        }
    }

    /// <summary>Whether SQLite itself finds one statement alone in an agent's text, and one that only reads, none of it run; the
    /// connection held to such from now on. True too of a text whose first statement it can't read, which fails so as it
    /// runs, nothing after it reached.</summary>
    internal static bool ReadsAlone(SqliteConnection connection, string text)
    {
        SQLitePCL.sqlite3 handle = connection.Handle!;
        (IReadOnlySet<string> reading, IReadOnlySet<string> asking) = DatabaseKind.Sqlite.Engine.Pragmas;
        bool pragma = false;
        bool changes = false;
        int set = SQLitePCL.raw.sqlite3_set_authorizer(handle, (_, action, first, second, _, _) =>
        {
            pragma |= action == SQLitePCL.raw.SQLITE_PRAGMA;
            changes |= action is SQLitePCL.raw.SQLITE_INSERT or SQLitePCL.raw.SQLITE_UPDATE or SQLitePCL.raw.SQLITE_DELETE;
            return AuthorizedToRead(action, first.utf8_to_string(), second.utf8_to_string(), reading, asking);
        }, null);
        if (set != SQLitePCL.raw.SQLITE_OK)
        {
            throw new DatabaseClientException(Words.Verbatim(SQLitePCL.raw.sqlite3_errstr(set).utf8_to_string()));
        }
        int first = SQLitePCL.raw.sqlite3_prepare_v2(handle, text, out SQLitePCL.sqlite3_stmt only, out string rest);
        if ((first & 0xFF) is SQLitePCL.raw.SQLITE_ERROR or SQLitePCL.raw.SQLITE_AUTH)
        {
            return true;
        }
        // Any other failure (the file locked) may pass before the text runs, so it is said now and nothing runs.
        SqliteException.ThrowExceptionForRC(first, handle);
        using (only)
        {
            // A pragma let through reads by its name, though SQLite counts one (journal_mode) as writing whatever it is given.
            if (!only.IsInvalid && SQLitePCL.raw.sqlite3_stmt_readonly(only) == 0 && (!pragma || changes))
            {
                return false;
            }
        }
        // What is left holds nothing but white space and comments, each of which SQLite reads as no statement.
        while (rest.Length > 0)
        {
            int next = SQLitePCL.raw.sqlite3_prepare_v2(handle, rest, out SQLitePCL.sqlite3_stmt more, out string after);
            using (more)
            {
                if (next != SQLitePCL.raw.SQLITE_OK || !more.IsInvalid)
                {
                    return false;
                }
            }
            rest = after.Length < rest.Length ? after : string.Empty;
        }
        return true;
    }

    /// <summary>What SQLite's authorizer answers an agent's read: rows, functions and the pragmas that read, and no database
    /// attached, transaction or change of the schema. Rows written are let be, as a module may ready its own writes as it is
    /// read (an R-tree's); a statement that writes any is refused whole (<see cref="ReadsAlone"/>).</summary>
    internal static int AuthorizedToRead(int action, string? first, string? second, IReadOnlySet<string> reading, IReadOnlySet<string> asking) => action switch
    {
        SQLitePCL.raw.SQLITE_SELECT or SQLitePCL.raw.SQLITE_READ or SQLitePCL.raw.SQLITE_FUNCTION or SqliteRecursive => SQLitePCL.raw.SQLITE_OK,
        SQLitePCL.raw.SQLITE_INSERT or SQLitePCL.raw.SQLITE_UPDATE or SQLitePCL.raw.SQLITE_DELETE => SQLitePCL.raw.SQLITE_OK,
        SQLitePCL.raw.SQLITE_PRAGMA when first is not null && (second is null ? reading : asking).Contains(first.ToUpperInvariant()) => SQLitePCL.raw.SQLITE_OK,
        _ => SQLitePCL.raw.SQLITE_DENY,
    };

    /// <summary>SQLite's action of a recursive query, SQLITE_RECURSIVE, which the driver names nowhere.</summary>
    private const int SqliteRecursive = 33;

    /// <summary>What SQLite's authorizer answers of an action as a statement is read: an attach (VACUUM INTO's among them)
    /// only of a database in memory or a file inside <paramref name="reach"/>, one whose name is worked out as it runs, which
    /// SQLite gives as none here, never; a held pragma never set, the rest let be.</summary>
    internal static int Authorized(int action, string? first, string? second, string? reach) => action switch
    {
        SQLitePCL.raw.SQLITE_ATTACH when first is null || !Attachable(first, reach) => SQLitePCL.raw.SQLITE_DENY,
        SQLitePCL.raw.SQLITE_PRAGMA when second is not null && first is not null && SqliteHeld.Contains(first) => SQLitePCL.raw.SQLITE_DENY,
        _ => SQLitePCL.raw.SQLITE_OK,
    };

    /// <summary>Whether SQLite may attach <paramref name="file"/>: a database in memory or a temporary one (no name), or a
    /// plain path SQLite takes from Passenger's working folder where relative, which leads inside <paramref name="reach"/>,
    /// its links followed; never a URI, nor a path whose asking would reach another machine.</summary>
    private static bool Attachable(string file, string? reach)
    {
        if (file is "" or ":memory:")
        {
            return true;
        }
        if (reach is null || file.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        try
        {
            string full = Path.GetFullPath(file);
            return FoundPaths.Askable(full, [reach]) && PathNames.IsUnder(PathNames.Canonical(full), reach);
        }
        catch (Exception unread) when (unread is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>What a statement's failure says in Passenger's words where the lock refused it: DuckDB's file outside what it
    /// reaches, named (a secret an address holds masked), one written inside the folder <paramref name="source"/> reaches said
    /// to lead out of it, as DuckDB follows its links before it judges; SQLite's authorizer's refusal; a MySQL server's asking
    /// for a file of this machine's; null for any other.</summary>
    internal static Words? Refused(Exception error, DatabaseSource? source = null)
    {
        const string Opening = "Permission Error: Cannot access ";
        const string Closing = "\" - file system operations are disabled by configuration";
        if (error is DuckDBException && error.Message.IndexOf(Opening, StringComparison.Ordinal) is int at and >= 0
            && error.Message.IndexOf('"', at + Opening.Length) is int open and >= 0 && error.Message.IndexOf(Closing, open + 1, StringComparison.Ordinal) is int close and >= 0)
        {
            string file = error.Message[(open + 1)..close];
            return Path.IsPathFullyQualified(file) && source is not null && Of(source) is { } reach && PathNames.IsUnder(Path.GetFullPath(file), reach)
                ? Refusals.DuckDbLinkOutside(Containers.ContainerSecrets.InSaid(file))
                : Refusals.DuckDbFileOutside(Containers.ContainerSecrets.InSaid(file));
        }
        if (error is MySqlException { InnerException: NotSupportedException })
        {
            // The driver's answer to a server asking for a file, which the connection keeps it from sending.
            return ServerAskedFileException.Said(DatabaseKind.MySql);
        }
        return error is SqliteException { SqliteErrorCode: SQLitePCL.raw.SQLITE_AUTH } ? Refusals.SqliteReachOutside : null;
    }
}

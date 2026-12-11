using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Database;

/// <summary>The open folder's database files, SQLite's and DuckDB's, each a connection DB Deck offers as found in the folder
/// (<see cref="Source"/>): looked for among the files the folder's index lists (<see cref="Workspace.FileIndex"/>), never by
/// a walk of their own, past hidden folders; a file with a database's extension taken for one only where its header says
/// so, read off the window's thread.</summary>
public static class DatabaseFiles
{
    /// <summary>The most database files a folder offers, the nearest first, as the index lists them.</summary>
    public const int Most = 500;

    /// <summary>The extensions a database file is looked for by, its header saying whether it is one.</summary>
    private static readonly string[] Extensions = [".db", ".sqlite", ".sqlite3", ".db3", ".s3db", ".sl3", ".duckdb", ".ddb"];

    /// <summary>Where DuckDB's magic bytes stand in its file: after its header block's checksum.</summary>
    private const int DuckDbMagicAt = 8;

    /// <summary>SQLite's header, its file's first bytes.</summary>
    private static ReadOnlySpan<byte> SqliteHeader => "SQLite format 3\0"u8;

    /// <summary>DuckDB's magic bytes.</summary>
    private static ReadOnlySpan<byte> DuckDbMagic => "DUCK"u8;

    /// <summary>Whether a file of the folder may be a database file, by its path from the folder: a database's extension,
    /// outside hidden folders.</summary>
    public static bool MayBe(ReadOnlySpan<char> relative) =>
        PathNames.HasExtension(relative, Extensions) && !IgnoredFolders.AnyHidden(Path.GetDirectoryName(relative));

    /// <summary>Whether a file come or gone, by its path from the folder, changes what DB Deck finds there: a database file,
    /// or a file DuckDB reads as a table.</summary>
    public static bool Concerns(string relative) => MayBe(relative) || DuckDbFiles.Reads(relative);

    /// <summary>What database a file is by its header: SQLite's, DuckDB's, or null for neither and for what only looks like a
    /// file (a FIFO, whose open waits for a writer); <paramref name="unread"/> for one that cannot be read now, as while its
    /// engine holds it locked (on macOS DuckDB's lock refuses the shared lock .NET takes to read). Reads the disk.</summary>
    public static DatabaseKind? KindOf(string path, DatabaseKind? unread = null)
    {
        if (FileKinds.Of(path) is not (null or FileKind.File))
        {
            return null;
        }
        try
        {
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Span<byte> start = stackalloc byte[SqliteHeader.Length];
            int read = stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);
            return read == start.Length && start.SequenceEqual(SqliteHeader) ? DatabaseKind.Sqlite
                : read >= DuckDbMagicAt + DuckDbMagic.Length && start.Slice(DuckDbMagicAt, DuckDbMagic.Length).SequenceEqual(DuckDbMagic) ? DatabaseKind.DuckDb
                : null;
        }
        catch (Exception held) when (held is IOException or UnauthorizedAccessException)
        {
            return unread;
        }
    }

    /// <summary>The folder's database files among those its index lists (by their paths from <paramref name="root"/>), each
    /// by its canonical path with its kind, at most <see cref="Most"/>, those whose links lead out of the folder passed over,
    /// one that cannot be read now taken as <paramref name="known"/> has it; and whether it holds a file DuckDB reads as a
    /// table there. Reads the disk.</summary>
    public static (IReadOnlyList<(string Path, DatabaseKind Kind)> Databases, bool TableFiles) In(string root, IReadOnlyList<string> files,
        IReadOnlyDictionary<string, DatabaseKind> known)
    {
        string top = PathNames.Canonical(root);
        List<(string, DatabaseKind)> databases = [];
        bool tableFiles = false;
        foreach (string relative in files)
        {
            if (MayBe(relative) && databases.Count < Most && Inside(relative) is { } file
                && KindOf(file, known.TryGetValue(file, out DatabaseKind was) ? was : null) is { } kind)
            {
                databases.Add((file, kind));
            }
            tableFiles = tableFiles || DuckDbFiles.Reads(relative) && Inside(relative) is not null;
        }
        return (databases, tableFiles);

        // A file's canonical path where it lies in the folder once its links are followed, as DuckDB judges what it reads.
        string? Inside(string relative) => PathNames.Canonical(Path.Join(top, relative)) is var file && PathNames.IsUnder(file, top) ? file : null;
    }

    /// <summary>A database file of the folder as a connection found there, named by its path from the folder.</summary>
    public static DatabaseSource Source(string folder, string file, DatabaseKind kind) =>
        new(PathNames.Relative(file, folder) ?? Path.GetFileName(file), kind, folder)
        {
            ConnectionString = DatabaseKinds.With(string.Empty, "Data Source", file),
            FoundWhere = DatabaseWords.FoundInFolder,
        };
}

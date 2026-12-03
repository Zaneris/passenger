using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>The open folder's Parquet and CSV files as a DuckDB connection reads them: listed under a schema of their own by
/// their paths from the folder, each read by its full path, as DuckDB reads nothing else (<see cref="DatabaseReach"/>), a
/// console's <c>SELECT * FROM 'sales/2026.parquet'</c> made one (<see cref="SqlText.Rooted"/>).</summary>
public static class DuckDbFiles
{
    /// <summary>The schema the folder's files are listed under, a name no DuckDB catalog gives its own.</summary>
    [VerbatimWords("a name: the schema's, and the connection's that reads the files, which agents' tools name too")]
    public const string Schema = "Folder files";

    /// <summary>The most files listed, the nearest first.</summary>
    public const int Most = 500;

    /// <summary>Whether a file is one DuckDB reads as a table: Parquet, CSV or tab-separated.</summary>
    public static bool Reads(string path) => PathNames.HasExtension(path, [".parquet", ".csv", ".tsv"]);

    /// <summary>The folder's files DuckDB reads, by their paths from it in forward slashes, past build output, dependencies
    /// and hidden folders, and links leading out of it, which DuckDB refuses.</summary>
    public static IReadOnlyList<string> Under(string folder) => !Directory.Exists(folder) ? []
        : [.. PathNames.FilesUnder(folder, ProjectFolders.Enters).SelectMany(f => f.Files).Where(file => Reads(file) && Inside(file, folder)).Take(Most)
            .Select(file => PathNames.Relative(file, folder)).OfType<string>()];

    /// <summary>Whether a file of the folder lies in it once its links are followed, as DuckDB judges what it reads.</summary>
    private static bool Inside(string file, string folder) => PathNames.IsUnder(PathNames.Canonical(file), PathNames.Canonical(folder));

    /// <summary>The folder's DuckDB database files, by their full paths, and whether it holds a file DuckDB reads as a table,
    /// from one walk past build output, dependencies and hidden folders.</summary>
    public static (IReadOnlyList<string> Databases, bool Files) In(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return ([], false);
        }
        List<string> databases = [];
        bool files = false;
        foreach (string file in PathNames.FilesUnder(folder, ProjectFolders.Enters).SelectMany(f => f.Files).Take(Most * 20))
        {
            if (PathNames.HasExtension(file, [".duckdb"]) && databases.Count < Most)
            {
                databases.Add(file);
            }
            files = files || Reads(file) && Inside(file, folder);
        }
        return (databases, files);
    }

    /// <summary>A listed file's full path in the folder, canonical as DuckDB's lock names the folder.</summary>
    public static string PathOf(string folder, string relative) => Path.GetFullPath(Path.Join(PathNames.Canonical(folder), relative));

    /// <summary>A listed file as a query reads it: its full path (<see cref="PathOf"/>) as a string, which DuckDB reads by
    /// its extension.</summary>
    public static string Read(string folder, string relative) => "'" + PathOf(folder, relative).Replace("'", "''", StringComparison.Ordinal) + "'";
}

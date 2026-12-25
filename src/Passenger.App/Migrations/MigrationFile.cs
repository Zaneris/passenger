using Passenger.Core;

namespace Passenger.App.Migrations;

/// <summary>A migration's file as a tree, a tab and a list name it: the migration's name first, then when it was made, where
/// its file's own name begins with fourteen digits. Known by the designer file beside it, never by its name alone; the
/// file keeps its name, which its tip shows and a search finds.</summary>
public sealed record MigrationFile(string Name, DateTimeOffset Made)
{
    /// <summary>When it was made, short, after its name.</summary>
    public Words When => Moments.Words(Made);

    /// <summary>When it was made and the folder it is in, where a list says each file's folder.</summary>
    public Words Placed(string? folder) => string.IsNullOrEmpty(folder) ? When : MigrationsWords.DatedIn(date: When, folder: folder);

    /// <summary>A file as a migration's; null for any other, asking of the disk only a file named as one.</summary>
    public static MigrationFile? Of(string path) => Of(path, File.Exists);

    /// <summary>The migrations among the files of a folder, by path.</summary>
    public static IReadOnlyDictionary<string, MigrationFile> Among(IReadOnlyCollection<string> files)
    {
        Dictionary<string, MigrationFile> found = new(PathNames.Comparer);
        HashSet<string>? held = null;
        foreach (string file in files)
        {
            if (Of(file, designer => (held ??= new HashSet<string>(files, PathNames.Comparer)).Contains(designer)) is { } migration)
            {
                found[file] = migration;
            }
        }
        return found;
    }

    /// <summary>Whether a file of a folder holding these migrations is one dotnet ef writes for itself: a migration's designer
    /// file, or the model snapshot, which it writes again with each.</summary>
    public static bool IsEfsOwn(string path, IReadOnlyDictionary<string, MigrationFile> migrations) => migrations.Count > 0
        && (path.EndsWith(Snapshot, StringComparison.OrdinalIgnoreCase) || EfMigrationFile.WrittenName(path) is { } written && migrations.ContainsKey(written));

    /// <summary>A folder's files in its order, its migrations first, the newest at the top.</summary>
    public static IEnumerable<T> NewestFirst<T>(IEnumerable<T> files, Func<T, string> pathOf, IReadOnlyDictionary<string, MigrationFile> migrations) => migrations.Count == 0 ? files
        : files.OrderBy(f => migrations.ContainsKey(pathOf(f)) ? 0 : 1).ThenByDescending(f => migrations.TryGetValue(pathOf(f), out MigrationFile? of) ? of.Made : default);

    /// <summary>What ends the name of the file a context's model snapshot is written in.</summary>
    private const string Snapshot = "ModelSnapshot.cs";

    private static MigrationFile? Of(string path, Func<string, bool> holds) => EfMigrationFile.DesignerName(path) is { } designer && Path.GetFileNameWithoutExtension(path) is var id
        && EfMigrationSet.MadeAt(id) is { } made && holds(designer) ? new MigrationFile(EfMigrationSet.NameOf(id), made) : null;
}

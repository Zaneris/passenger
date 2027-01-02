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
    public static MigrationFile? Of(string path) => EfMigrationFile.DesignerName(path) is { } designer && File.Exists(designer) ? Named(path) : null;

    private static readonly IReadOnlyDictionary<string, MigrationFile> None = new Dictionary<string, MigrationFile>();

    /// <summary>The migrations among what a folder holds, by path; <paramref name="pathOf"/> gives a file's, null for what is
    /// none. Told by the names alone, so a folder with none, as nearly every one, costs a look at each and nothing kept.</summary>
    public static IReadOnlyDictionary<string, MigrationFile> Among<T>(IReadOnlyList<T> held, Func<T, string?> pathOf)
    {
        Dictionary<string, MigrationFile>? found = null;
        HashSet<string>? paths = null;
        for (int i = 0; i < held.Count; i++)
        {
            if (pathOf(held[i]) is { } path && EfMigrationFile.DesignerName(path) is { } designer
                && (paths ??= held.Select(pathOf).OfType<string>().ToHashSet(PathNames.Comparer)).Contains(designer))
            {
                (found ??= new Dictionary<string, MigrationFile>(PathNames.Comparer))[path] = Named(path);
            }
        }
        return found ?? None;
    }

    /// <summary>A file named as a migration's (<see cref="EfMigrationFile.DesignerName"/>) by its name.</summary>
    private static MigrationFile Named(string path)
    {
        string id = Path.GetFileNameWithoutExtension(path);
        return new MigrationFile(EfMigrationSet.NameOf(id), EfMigrationSet.MadeAt(id)!.Value);
    }

    /// <summary>Whether a file of a folder holding these migrations is one dotnet ef writes for itself: a migration's designer
    /// file, or the model snapshot, which it writes again with each.</summary>
    public static bool IsEfsOwn(string path, IReadOnlyDictionary<string, MigrationFile> migrations) => migrations.Count > 0
        && (path.EndsWith(Snapshot, StringComparison.OrdinalIgnoreCase) || EfMigrationFile.WrittenName(path) is { } written && migrations.ContainsKey(written));

    /// <summary>A folder's files in its order, its migrations first, the newest at the top; as given where it holds none.</summary>
    public static List<T> NewestFirst<T>(List<T> files, Func<T, string> pathOf, IReadOnlyDictionary<string, MigrationFile> migrations) => migrations.Count == 0 ? files
        : [.. files.OrderBy(f => migrations.ContainsKey(pathOf(f)) ? 0 : 1).ThenByDescending(f => migrations.TryGetValue(pathOf(f), out MigrationFile? of) ? of.Made : default)];

    /// <summary>What ends the name of the file a context's model snapshot is written in.</summary>
    private const string Snapshot = "ModelSnapshot.cs";
}

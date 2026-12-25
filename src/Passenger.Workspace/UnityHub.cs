using System.Text.Json;
using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>What Unity Hub keeps of the editors on this machine, read as data from its folder (<see cref="UnityUserFolders.Hub"/>):
/// the folder it installs editors in where the person chose one, and its list of editors, which holds those the person added
/// from elsewhere, in the Hub or by the unity command. What does not read as such says nothing.</summary>
public static class UnityHub
{
    /// <summary>The file naming the folder the person chose for editors: a JSON text, empty where they chose none.</summary>
    public const string InstallFolderFile = "secondaryInstallPath.json";

    /// <summary>The file of the Hub's list: each editor an item of its data, with its version and its executables' paths.</summary>
    public const string ListFile = "editors-v2.json";

    /// <summary>The list of an earlier Hub: each editor a member named for its version.</summary>
    public const string EarlierListFile = "editors.json";

    /// <summary>The most of a file of the Hub's that is read.</summary>
    private const long Most = 4 * 1024 * 1024;

    /// <summary>The folder the person had the Hub whose folder is <paramref name="hub"/> install editors in; null where they
    /// chose none. It reads the disk.</summary>
    public static string? InstallFolder(string hub) =>
        Read(Path.Combine(hub, InstallFolderFile)) is { ValueKind: JsonValueKind.String } chosen && chosen.GetString() is { } folder && Asked(folder) ? folder : null;

    /// <summary>The editors listed by the Hub whose folder is <paramref name="hub"/> that are there, the first of each one's
    /// paths that is an editor, of the version the list gives. It reads the disk.</summary>
    public static IReadOnlyList<UnityEditor> Listed(string hub)
    {
        IEnumerable<JsonElement> earlier = Read(Path.Combine(hub, EarlierListFile)) is { ValueKind: JsonValueKind.Object } members
            ? members.EnumerateObject().Select(member => member.Value) : [];
        return [.. JsonMembers.Items(Read(Path.Combine(hub, ListFile)), "data").Concat(earlier).Select(Editor).OfType<UnityEditor>()];
    }

    private static UnityEditor? Editor(JsonElement listed)
    {
        IEnumerable<string> paths = JsonMembers.Text(listed, "location") is { } one ? [one] : JsonMembers.Texts(listed, "location");
        UnityEditor? found = paths.Where(Asked).Select(path => UnityEditors.At(ExecutableAt(path))).OfType<UnityEditor>().FirstOrDefault();
        string version = JsonMembers.Text(listed, "version") is { } said && UnityEditors.IsVersion(said) ? said : found?.Version ?? string.Empty;
        return found is null || version.Length == 0 ? null : found with { Version = version };
    }

    /// <summary>The executable a listed path leads to: the path itself, or the one in it where it is an app bundle or an
    /// editor's folder.</summary>
    private static string ExecutableAt(string path) =>
        !Directory.Exists(path) ? path
            : OperatingSystem.IsMacOS() && path.TrimEnd('/').EndsWith(".app", StringComparison.OrdinalIgnoreCase)
                ? Path.Combine(path, "Contents", "MacOS", UnityPrograms.EditorExecutable)
                : UnityEditors.ExecutableIn(path);

    private static bool Asked(string path) => Path.IsPathFullyQualified(path) && FoundPaths.Askable(path);

    private static JsonElement? Read(string file)
    {
        try
        {
            FileInfo kept = new(file);
            if (!kept.Exists || kept.Length > Most)
            {
                return null;
            }
            using FileStream stream = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using JsonDocument document = JsonDocument.Parse(stream);
            return document.RootElement.Clone();
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }
}

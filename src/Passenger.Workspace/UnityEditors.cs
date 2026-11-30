namespace Passenger.Workspace;

/// <summary>A Unity editor installed as Unity Hub lays one out: its version, the folder named for it, and its executable.</summary>
public sealed record UnityEditor(string Version, string Folder, string Executable);

/// <summary>The Unity editors installed where Unity Hub puts them, each version in a folder of its own under the Hub's
/// Editor folder: on macOS the machine's Applications and the person's own, on Windows Program Files, on Linux the
/// person's home.</summary>
public static class UnityEditors
{
    /// <summary>The folders Unity Hub installs editors in on this system.</summary>
    public static IReadOnlyList<string> Folders
    {
        get
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return OperatingSystem.IsMacOS() ? ["/Applications/Unity/Hub/Editor", Path.Combine(home, "Applications", "Unity", "Hub", "Editor")]
                : OperatingSystem.IsWindows() ? [Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Unity", "Hub", "Editor")]
                : [Path.Combine(home, "Unity", "Hub", "Editor")];
        }
    }

    /// <summary>A version folder's editor executable as the Hub lays it out on this system.</summary>
    public static string ExecutableIn(string version) =>
        OperatingSystem.IsMacOS() ? Path.Combine(version, "Unity.app", "Contents", "MacOS", "Unity")
            : Path.Combine(version, "Editor", OperatingSystem.IsWindows() ? "Unity.exe" : "Unity");

    /// <summary>Each editor installed, newest version name first; it reads the disk, so off the window's thread.</summary>
    public static IReadOnlyList<UnityEditor> Installed() =>
        [.. Folders.Where(Directory.Exists)
            .SelectMany(Directory.EnumerateDirectories)
            .Select(version => new UnityEditor(Path.GetFileName(version), version, ExecutableIn(version)))
            .Where(editor => File.Exists(editor.Executable))
            .OrderByDescending(editor => editor.Version, StringComparer.Ordinal)];

    /// <summary>The editor of the version a project was last opened with, where it is installed.</summary>
    public static UnityEditor? For(string project) =>
        UnityProject.EditorVersion(project) is { } version ? Installed().FirstOrDefault(editor => editor.Version == version) : null;
}

using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>A Unity project, as Unity lays one out: its assets under Assets, its embedded packages under Packages, the
/// editor version it was last opened with in ProjectSettings/ProjectVersion.txt, and what Unity makes of it (the packages
/// it fetched among them) under Library.</summary>
public static class UnityProject
{
    /// <summary>The file naming the editor version a project was last opened with, below the project's folder.</summary>
    public const string VersionFile = "ProjectSettings/ProjectVersion.txt";

    /// <summary>The folder of a project's assets, its scripts among them.</summary>
    public const string Assets = "Assets";

    /// <summary>The folder of a project's package manifest and embedded packages.</summary>
    public const string Packages = "Packages";

    /// <summary>The folder of what Unity makes of a project, the packages it fetched among them.</summary>
    public const string Library = "Library";

    /// <summary>The folder, below a project's, of the packages Unity fetched for it, each in a folder of its own, kept as fetched.</summary>
    public static readonly string PackageCache = Path.Combine(Library, "PackageCache");

    /// <summary>The line of <see cref="VersionFile"/> naming the version.</summary>
    private const string VersionKey = "m_EditorVersion:";

    /// <summary>Whether a folder is a Unity project: its version file and its Assets folder are there.</summary>
    public static bool IsProject(string folder) =>
        File.Exists(Path.Combine(folder, VersionFile)) && Directory.Exists(Path.Combine(folder, Assets));

    /// <summary>The Unity project a folder lies in, the nearest folder up from it that is one, or null.</summary>
    public static string? Of(string folder) =>
        FoldersUp.From(folder).FirstOrDefault(up => FoldersUp.Found(up, VersionFile) is not null && FoldersUp.Found(up, Assets) is not null);

    /// <summary>The editor version a project was last opened with (7000.0.0a22), as its version file's text names it, or null.</summary>
    public static string? EditorVersionOf(string text)
    {
        foreach (string line in text.Split('\n'))
        {
            string trimmed = line.Trim();
            if (trimmed.StartsWith(VersionKey, StringComparison.Ordinal) && trimmed[VersionKey.Length..].Trim() is { Length: > 0 } version)
            {
                return version;
            }
        }
        return null;
    }

    /// <summary>The editor version a project was last opened with, read from its version file, or null.</summary>
    public static string? EditorVersion(string project)
    {
        try
        {
            return EditorVersionOf(File.ReadAllText(Path.Combine(project, VersionFile)));
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The folder under a project's Library where Unity's MSBuild compilation keeps what it knows of each compilation's
    /// projects, a file of each named for what it compiled and the configuration it compiled in (EditorRelease.json).</summary>
    public static readonly string CompilationData = Path.Combine(Library, "MSBuild", "ProjectData");

    /// <summary>What names a compilation of the editor's code among those files, before its configuration.</summary>
    private const string EditorCompilation = "Editor";

    /// <summary>The configuration Unity's MSBuild compilation last compiled the editor's code in (Release, Debug while the
    /// editor compiles for debugging), whose outputs the projects it wrote reference one another by, as the newest of its
    /// files under <see cref="CompilationData"/> names it; null where it has compiled none. It reads the disk.</summary>
    public static string? CompiledAs(string project)
    {
        try
        {
            FileInfo? newest = new DirectoryInfo(Path.Combine(project, CompilationData)).EnumerateFiles(EditorCompilation + "*.json")
                .MaxBy(file => file.LastWriteTimeUtc);
            string? configuration = newest is null ? null : Path.GetFileNameWithoutExtension(newest.Name)[EditorCompilation.Length..];
            return configuration is { Length: > 0 } && configuration.All(char.IsAsciiLetterOrDigit) ? configuration : null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The folders of a project whose source its people write: its assets and its embedded packages, never what
    /// Unity fetched into Library.</summary>
    public static IReadOnlyList<string> OwnFolders(string project) => [Path.Combine(project, Assets), Path.Combine(project, Packages)];

    /// <summary>Whether a project file is one Unity compiles itself for a project: at the project's top, where its Visual
    /// Studio Editor package writes each assembly's and its MSBuild mode its entry point's, or below its assets, its packages
    /// or its Library, where its MSBuild mode writes each assembly's (.gen.csproj) beside its sources.</summary>
    public static bool Compiles(string project, string file) =>
        Path.GetDirectoryName(file) is { } folder && (PathNames.Same(folder, project)
            || PathNames.IsUnder(file, Path.Combine(project, Assets)) || PathNames.IsUnder(file, Path.Combine(project, Packages)) || PathNames.IsUnder(file, Path.Combine(project, Library)));
}

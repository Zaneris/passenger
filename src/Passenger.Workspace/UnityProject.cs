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

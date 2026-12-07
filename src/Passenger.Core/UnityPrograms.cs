namespace Passenger.Core;

/// <summary>Which of Unity's programs a process runs: its editor, on a project, or a player built from one.</summary>
public enum UnityProgramKind
{
    Editor,
    Player,
}

/// <summary>A Unity program running: its kind, its name (the project's folder's for an editor, the player's own), and the
/// project folder an editor has open, as its command line names it; null for a player, or an editor named none.</summary>
public sealed record UnityProgram(UnityProgramKind Kind, string Name, string? Project);

/// <summary>Unity's programs told by their executables, as Unity's installations and builds lay them out: a player carries
/// Unity's player library (in its bundle's Frameworks on macOS, beside it as UnityPlayer.dll or UnityPlayer.so elsewhere);
/// the editor is Unity's own executable, in Unity.app on macOS and with its Data folder beside it elsewhere.</summary>
public static class UnityPrograms
{
    /// <summary>The editor's executable, without Windows' .exe.</summary>
    public const string EditorExecutable = "Unity";

    /// <summary>The editor's flag naming the project it opens, which it reads in any letter case.</summary>
    public const string ProjectFlag = "-projectPath";

    /// <summary>The flags every start of Unity's editor or a player that shows nothing is given: batch mode, and no graphics
    /// device, so no window opens whatever the project's layout or scenes would show.</summary>
    public static readonly IReadOnlyList<string> Windowless = ["-batchmode", "-nographics"];

    /// <summary>The Unity program a process runs, or null for any other (or one whose executable the system did not give).</summary>
    public static UnityProgram? Of(DotnetProcess process) => process.ExecutablePath is { } path ? Of(path, process.CommandWords) : null;

    /// <summary>The Unity program the executable at <paramref name="path"/> is, run with <paramref name="words"/> (its own path
    /// first), or null for any other.</summary>
    public static UnityProgram? Of(string path, IReadOnlyList<string> words)
    {
        string? folder = Path.GetDirectoryName(path);
        if (folder is null)
        {
            return null;
        }
        string name = Path.GetFileNameWithoutExtension(path);
        if (PlayerBundle(folder) is { } bundle)
        {
            return new UnityProgram(UnityProgramKind.Player, Path.GetFileNameWithoutExtension(bundle), null);
        }
        if (File.Exists(Path.Combine(folder, "UnityPlayer.dll")) || File.Exists(Path.Combine(folder, "UnityPlayer.so")))
        {
            return new UnityProgram(UnityProgramKind.Player, name, null);
        }
        if (!name.Equals(EditorExecutable, StringComparison.Ordinal) || !IsEditorFolder(folder))
        {
            return null;
        }
        string? project = ProjectIn(words);
        return new UnityProgram(UnityProgramKind.Editor, project is null ? EditorExecutable : Path.GetFileName(Path.TrimEndingDirectorySeparator(project)), project);
    }

    /// <summary>The project an editor's words open (<see cref="ProjectFlag"/>, then the folder), or null where they name none.</summary>
    public static string? ProjectIn(IReadOnlyList<string> words)
    {
        for (int i = 1; i + 1 < words.Count; i++)
        {
            if (words[i].Equals(ProjectFlag, StringComparison.OrdinalIgnoreCase) && words[i + 1].Length > 0)
            {
                return words[i + 1];
            }
        }
        return null;
    }

    /// <summary>A macOS app bundle whose executable lies in <paramref name="folder"/> (its Contents/MacOS) and that carries
    /// Unity's player library: the bundle's path, else null.</summary>
    private static string? PlayerBundle(string folder) =>
        Path.GetFileName(folder) == "MacOS" && Path.GetDirectoryName(folder) is { } contents && Path.GetDirectoryName(contents) is { } bundle
        && bundle.EndsWith(".app", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(contents, "Frameworks", "UnityPlayer.dylib"))
            ? bundle
            : null;

    /// <summary>Whether the editor's executable lies where an installation puts it: Unity.app's Contents/MacOS, else beside
    /// its Data folder.</summary>
    private static bool IsEditorFolder(string folder) =>
        OperatingSystem.IsMacOS()
            ? Path.GetFileName(folder) == "MacOS" && Path.GetDirectoryName(Path.GetDirectoryName(folder)) is { } bundle && bundle.EndsWith(".app", StringComparison.OrdinalIgnoreCase)
            : Directory.Exists(Path.Combine(folder, "Data"));
}

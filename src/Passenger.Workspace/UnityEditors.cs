using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>A Unity editor installed as Unity Hub lays one out: its version, the folder named for it, and its executable.</summary>
public sealed record UnityEditor(string Version, string Folder, string Executable);

/// <summary>The Unity editors installed here: where Unity Hub puts them, each version in a folder of its own under the Hub's
/// Editor folder (on macOS the machine's Applications and the person's own, on Windows Program Files, on Linux the
/// person's home), in the folder the person chose for them instead, and wherever else the Hub's list says one is
/// (<see cref="UnityHub"/>).</summary>
public static class UnityEditors
{
    /// <summary>The folders Unity Hub installs editors in on this system where the person chose no other.</summary>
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

    /// <summary>The editor whose executable a person named: its version the name of the folder an installation lays it out
    /// in (Unity.app's on macOS, Editor's elsewhere) where that is a Unity version, else empty; null where no program is there.</summary>
    public static UnityEditor? At(string executable)
    {
        if (!Programs.Runs(executable))
        {
            return null;
        }
        string? inside = OperatingSystem.IsMacOS() ? MacBundles.Of(executable) : Path.GetDirectoryName(executable);
        string? folder = inside is null ? null : Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(inside));
        string version = folder is not null && Parse(Path.GetFileName(folder)) is not null ? Path.GetFileName(folder) : string.Empty;
        return new UnityEditor(version, folder ?? Path.GetDirectoryName(executable)!, executable);
    }

    /// <summary>Whether a text is a Unity version (7000.0.0b2).</summary>
    public static bool IsVersion(string text) => Parse(text) is not null;

    /// <summary>An editor's Resources, where it keeps its script and project templates: Unity.app's Contents on macOS, the Editor
    /// folder's Data elsewhere.</summary>
    public static string ResourcesOf(UnityEditor editor) => OperatingSystem.IsMacOS()
        ? Path.Combine(MacBundles.Of(editor.Executable) ?? Path.Combine(editor.Folder, "Unity.app"), "Contents", "Resources")
        : Path.Combine(Path.GetDirectoryName(editor.Executable)!, "Data", "Resources");

    /// <summary>Each editor installed, newest version first (<see cref="Newer"/>); it reads the disk, so off the window's thread.</summary>
    public static IReadOnlyList<UnityEditor> Installed() => Installed(Folders, UnityUserFolders.Hub);

    /// <summary>Each editor in a folder of its own under one of <paramref name="folders"/> or the folder a Unity Hub of
    /// <paramref name="hubs"/> installs editors in, and each those Hubs list, once however many ways lead to it, newest version
    /// first, those of one version as found.</summary>
    public static IReadOnlyList<UnityEditor> Installed(IReadOnlyList<string> folders, IReadOnlyList<string> hubs) =>
        [.. folders.Concat(hubs.Select(UnityHub.InstallFolder).OfType<string>())
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateDirectories(folder, "*", EveryFolder))
            .Select(version => new UnityEditor(Path.GetFileName(version), version, ExecutableIn(version)))
            .Where(editor => Programs.Runs(editor.Executable))
            .Concat(hubs.SelectMany(UnityHub.Listed))
            .DistinctBy(editor => PathNames.Canonical(editor.Executable), PathNames.Comparer)
            .OrderByDescending(editor => editor.Version, Newer)
            .ThenBy(editor => editor.Version, StringComparer.Ordinal)];

    /// <summary>A folder's own folders, hidden ones too, none where it may not be read.</summary>
    private static readonly EnumerationOptions EveryFolder = new() { AttributesToSkip = 0, IgnoreInaccessible = true };

    /// <summary>Unity's versions in the order Unity releases them: by their three numbers, then an alpha (a) before a beta
    /// (b) before the release (f) and its patches (p), each by its number (7000.0.0a9, 7000.0.0a23, 7000.0.0b1, 7000.0.0f1;
    /// 6000.0.9f1 before 6000.0.23f1), what follows by name; a name of no such form before every version.</summary>
    public static IComparer<string> Newer { get; } = Comparer<string>.Create((x, y) =>
    {
        (long[] Numbers, string After)? a = Parse(x), b = Parse(y);
        if (a is null || b is null)
        {
            return (a is not null).CompareTo(b is not null);
        }
        int order = a.Value.Numbers.AsSpan().SequenceCompareTo(b.Value.Numbers);
        return order != 0 ? order : string.CompareOrdinal(a.Value.After, b.Value.After);
    });

    /// <summary>A Unity version's numbers, its kind's place among a, b, f and p (another letter between b and f) after the
    /// three and its own number last, and what follows; null for a name of no such form.</summary>
    private static (long[] Numbers, string After)? Parse(string version)
    {
        string[] parts = version.Split('.', 3);
        if (parts.Length != 3 || !Whole(parts[0], out long major) || !Whole(parts[1], out long minor))
        {
            return null;
        }
        string last = parts[2];
        int letter = last.TakeWhile(char.IsAsciiDigit).Count();
        int end = letter + 1 + last.Skip(letter + 1).TakeWhile(char.IsAsciiDigit).Count();
        if (letter == last.Length || !char.IsAsciiLetterLower(last[letter]) || !Whole(last[..letter], out long patch) || !Whole(last[(letter + 1)..end], out long number))
        {
            return null;
        }
        int kind = last[letter] switch { 'a' => 0, 'b' => 1, 'f' => 3, 'p' => 4, _ => 2 };
        return ([major, minor, patch, kind, number], last[end..]);
    }

    /// <summary>The first Unity whose shader compiler takes no surface shader.</summary>
    private const string NoSurfaceShaders = "7000.0.0b1";

    /// <summary>Whether an editor of a version compiles no surface shaders.</summary>
    public static bool LacksSurfaceShaders(string version) => IsVersion(version) && Newer.Compare(version, NoSurfaceShaders) >= 0;

    private static bool Whole(string text, out long value) =>
        long.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out value);

    /// <summary>The flag naming the file an editor writes its log to, "-" for its standard output.</summary>
    public const string LogFlag = "-logFile";

    /// <summary>The log an editor run with <paramref name="words"/> (its own path first) writes: the file its -logFile names,
    /// else the one Unity writes on this system (Logs/Unity in the person's Library on macOS, Unity/Editor in local
    /// application data on Windows, .config/unity3d on Linux); null where it writes its log to its standard output.</summary>
    public static string? LogOf(IReadOnlyList<string> words)
    {
        for (int i = 1; i + 1 < words.Count; i++)
        {
            if (words[i].Equals(LogFlag, StringComparison.OrdinalIgnoreCase))
            {
                return words[i + 1] is "-" or "" ? null : words[i + 1];
            }
        }
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return OperatingSystem.IsMacOS() ? Path.Combine(home, "Library", "Logs", "Unity", "Editor.log")
            : OperatingSystem.IsWindows() ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Unity", "Editor", "Editor.log")
            : Path.Combine(home, ".config", "unity3d", "Editor.log");
    }

    /// <summary>The editor of the version a project was last opened with, where it is installed.</summary>
    public static UnityEditor? For(string project) =>
        UnityProject.EditorVersion(project) is { } version ? Installed().FirstOrDefault(editor => editor.Version == version) : null;
}

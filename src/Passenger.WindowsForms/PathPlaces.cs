using System.Diagnostics;

namespace Passenger.WindowsForms;

/// <summary>Where what an app asks of a disk by a path written for Windows is on this system. A drive is a folder of the app's own
/// (<see cref="DriveOf"/>), but for a person's own folder on it, which is the home here; a file written in another letter case than
/// it has is found; any other path is itself. What it knows of the system and the disk it is given.</summary>
[DebuggerNonUserCode]
public sealed class PathPlaces
{
    /// <summary>The folder the app's drives are in, one below it for each.</summary>
    public required string Drives { get; init; }

    /// <summary><see cref="Drives"/> with every link in it followed, as the system names the folder worked in.</summary>
    public required string DrivesFollowed { get; init; }

    public required string Home { get; init; }

    /// <summary>What <c>AppData\Roaming</c> of the person's folder is here.</summary>
    public required string Roaming { get; init; }

    /// <summary>What <c>AppData\Local</c> of the person's folder is here.</summary>
    public required string Local { get; init; }

    public required string Temporary { get; init; }

    /// <summary>Whether a file or folder is there.</summary>
    public required Func<string, bool> Exists { get; init; }

    /// <summary>The name in a folder that differs from one that is not there in letter case alone, of several always the same;
    /// null for none.</summary>
    public required Func<string, string, string?> Alike { get; init; }

    private const string Users = "Users", Everyones = "Public";

    /// <summary>What Windows takes before a path to read the rest as it is written.</summary>
    private static readonly string[] Verbatim = [@"\\?\", @"\\.\"];

    /// <summary>The folder that stands for a drive, by the name a file dialog shows it by.</summary>
    public string DriveOf(char letter) => $"{Drives.TrimEnd('/')}/Drive {char.ToUpperInvariant(letter)}";

    /// <summary>The path to ask the disk by. A name that holds a backslash itself is found by it where there is one.</summary>
    public string Of(string path)
    {
        if (path.Length == 0 || path.Contains(WindowsPath.Separator) && !WindowsPath.HasDrive(path) && Exists(path))
        {
            return path;
        }
        foreach (string before in Verbatim)
        {
            if (path.StartsWith(before, StringComparison.Ordinal) && WindowsPath.HasDrive(path.AsSpan(before.Length)))
            {
                path = path[before.Length..];
            }
        }
        return Found(Written(path));
    }

    /// <summary>The path in this system's own form, its letters as they were written, whether it is there or not.</summary>
    public string Written(string path)
    {
        if (!WindowsPath.IsWritten(path))
        {
            return path;
        }
        int root = WindowsPath.RootOf(path);
        if (root == 0 || path[0] == '/' || path.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return path.Replace(WindowsPath.Separator, '/');
        }
        // C:name is a name in the folder worked in.
        return root == 2 && path.Length > 2 ? path[2..].Replace(WindowsPath.Separator, '/') : OnDrive(WindowsPath.FromRoot(path));
    }

    private string OnDrive(string path)
    {
        string[] parts = path[3..].Split(WindowsPath.Separator);
        if (path[0] != 'C' || parts.Length < 2 || !Is(parts[0], Users) || parts[1].Length == 0 || Is(parts[1], Everyones))
        {
            return Below(DriveOf(path[0]), parts);
        }
        return parts[2..] switch
        {
            [var data, var kind, var temporary, .. var rest] when Is(data, "AppData") && Is(kind, "Local") && Is(temporary, "Temp") => Below(Temporary, rest),
            [var data, var kind, .. var rest] when Is(data, "AppData") && Is(kind, "Local") => Below(Local, rest),
            [var data, var kind, .. var rest] when Is(data, "AppData") && Is(kind, "Roaming") => Below(Roaming, rest),
            var rest => Below(Home, rest),
        };

        static bool Is(string part, string name) => part.Equals(name, StringComparison.OrdinalIgnoreCase);

        static string Below(string folder, string[] parts) => parts.Length == 0 || parts is [""] ? folder : $"{folder.TrimEnd('/')}/{string.Join('/', parts)}";
    }

    /// <summary>The path with each part that is not there taken for the one in its folder that differs in letter case alone, as
    /// Windows would find it; as written from the first that has none.</summary>
    private string Found(string path)
    {
        string whole = path.TrimEnd('/');
        // Another computer's is nowhere here: its name is no folder's of the root.
        if (whole.Length == 0 || path.StartsWith("//", StringComparison.Ordinal) || Exists(whole))
        {
            return path;
        }
        // Up to what is there, then down again by the names it holds.
        Stack<string> missing = new();
        string at = whole;
        while (at.Length > 0 && at != "/" && !Exists(at))
        {
            int parts = at.LastIndexOf('/');
            missing.Push(at[(parts + 1)..]);
            at = parts < 0 ? string.Empty : at[..parts].TrimEnd('/') is { Length: > 0 } above ? above : "/";
        }
        while (missing.TryPeek(out string? wanted) && wanted is not ("." or "..") && Alike(at.Length == 0 ? "." : at, wanted) is { } there)
        {
            missing.Pop();
            at = Next(at, there);
        }
        at = missing.Aggregate(at, Next);
        return path.EndsWith('/') ? at + "/" : at;

        static string Next(string folder, string name) => folder.Length == 0 ? name : folder.EndsWith('/') ? folder + name : $"{folder}/{name}";
    }

    /// <summary>A path of this system's as the app shows it: one on a drive by that, as the app named it and a person can write it
    /// again, any other as it is.</summary>
    public string Shown(string here)
    {
        string before = DriveOf('C')[..^1];
        if (!here.StartsWith(before, StringComparison.Ordinal))
        {
            before = $"{DrivesFollowed.TrimEnd('/')}{before[Drives.TrimEnd('/').Length..]}";
        }
        return here.Length <= before.Length || !here.StartsWith(before, StringComparison.Ordinal) || !char.IsAsciiLetterUpper(here[before.Length]) || (here.Length > before.Length + 1 && here[before.Length + 1] != '/')
            ? here : $"{here[before.Length]}:{WindowsPath.Separator}{here[(before.Length + 1)..].TrimStart('/').Replace('/', WindowsPath.Separator)}";
    }

    /// <summary>What a search answered below <paramref name="folder"/>, the place of what the app gave as <paramref name="given"/>, written from
    /// that as Windows would: code that takes its folder off the front, or parts a name at a backslash, finds both there.</summary>
    public static string Back(string given, string folder, string answer)
    {
        string below = folder.TrimEnd('/');
        if (given == folder || !answer.StartsWith(below + "/", StringComparison.Ordinal))
        {
            return answer;
        }
        char separator = WindowsPath.IsWritten(given) ? WindowsPath.Separator : '/';
        return $"{given}{(WindowsPath.IsSeparator(given[^1]) ? string.Empty : separator)}{answer[below.Length..].TrimStart('/').Replace('/', separator)}";
    }
}
